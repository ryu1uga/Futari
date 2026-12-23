using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Futari.Core.Contacts;
using Futari.Core.Crypto;

namespace Futari.Core.Vault;

/// <summary>
/// Bóveda en disco:
///   {root}/index.bin          índice cifrado con la clave de índice del dispositivo
///   {root}/items/{id}.bin     cada archivo cifrado con su propia clave aleatoria (guardada solo en el índice)
/// </summary>
public sealed class FileVault : IVault
{
    private const int IndexVersion = 1;
    private static readonly byte[] IndexAad = Encoding.ASCII.GetBytes("futari/index/v1");

    private readonly string _root;
    private readonly string _itemsDir;
    private readonly string _indexPath;
    private readonly DeviceKeyStore _keys;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public FileVault(string root, DeviceKeyStore keys)
    {
        _root = root;
        _itemsDir = Path.Combine(root, "items");
        _indexPath = Path.Combine(root, "index.bin");
        _keys = keys;
        Directory.CreateDirectory(_itemsDir);
    }

    public async Task<IReadOnlyList<VaultItem>> ListAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return ReadIndex().Entries
                .Select(ToItem)
                .OrderByDescending(i => i.SentAt)
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<VaultItem> ImportEnvelopeAsync(byte[] envelope, ContactBook contacts, CancellationToken ct = default)
    {
        var opened = Envelope.Open(_keys.PrivateKey, envelope);
        var senderKey = Base64Url.Encode(opened.SenderPublicKey);
        if (contacts.FindByPublicKey(senderKey) is null)
        {
            CryptographicOperations.ZeroMemory(opened.Media);
            throw new UnknownSenderException(Envelope.Fingerprint(opened.SenderPublicKey));
        }

        var kind = ParseKind(opened.Metadata.Kind);
        var envelopeHash = Convert.ToBase64String(SHA256.HashData(envelope));
        var id = Guid.NewGuid();
        var itemKey = RandomNumberGenerator.GetBytes(AeadBox.KeySize);

        try
        {
            var box = AeadBox.Seal(itemKey, opened.Media, id.ToByteArray());

            await _lock.WaitAsync(ct);
            try
            {
                var index = ReadIndex();

                // Si la red se cortó antes de confirmar, el remitente reintenta el mismo sobre: no se duplica.
                if (index.Entries.FirstOrDefault(e => e.EnvelopeHash == envelopeHash) is { } existing)
                {
                    return ToItem(existing);
                }

                var entry = new IndexEntry(
                    id,
                    kind,
                    opened.Metadata.MimeType,
                    opened.Metadata.SentAt,
                    DateTimeOffset.UtcNow,
                    opened.Media.LongLength,
                    opened.Metadata.Caption,
                    senderKey,
                    Convert.ToBase64String(itemKey),
                    envelopeHash);

                AtomicFile.WriteAllBytes(ItemPath(id), box);
                index.Entries.Add(entry);
                WriteIndex(index);
                return ToItem(entry);
            }
            finally
            {
                _lock.Release();
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(itemKey);
            CryptographicOperations.ZeroMemory(opened.Media);
        }
    }

    public async Task<byte[]> OpenAsync(Guid itemId, CancellationToken ct = default)
    {
        byte[] itemKey;
        await _lock.WaitAsync(ct);
        try
        {
            var entry = ReadIndex().Entries.FirstOrDefault(e => e.Id == itemId)
                ?? throw new KeyNotFoundException($"No existe el ítem {itemId}.");
            itemKey = Convert.FromBase64String(entry.ItemKey);
        }
        finally
        {
            _lock.Release();
        }

        try
        {
            var box = await File.ReadAllBytesAsync(ItemPath(itemId), ct);
            return AeadBox.Open(itemKey, box, itemId.ToByteArray());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(itemKey);
        }
    }

    public async Task DeleteAsync(Guid itemId, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var index = ReadIndex();
            if (index.Entries.RemoveAll(e => e.Id == itemId) == 0)
            {
                return;
            }

            // Primero se quita la clave del índice: sin ella el archivo ya no se puede descifrar.
            WriteIndex(index);

            var path = ItemPath(itemId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private string ItemPath(Guid id) => Path.Combine(_itemsDir, $"{id:N}.bin");

    private IndexFile ReadIndex()
    {
        if (!File.Exists(_indexPath))
        {
            return new IndexFile(IndexVersion, []);
        }

        var json = AeadBox.Open(_keys.IndexKey, File.ReadAllBytes(_indexPath), IndexAad);
        try
        {
            var index = JsonSerializer.Deserialize<IndexFile>(json, Envelope.JsonOptions)
                ?? throw new InvalidDataException("Índice de la bóveda vacío.");
            if (index.Version != IndexVersion)
            {
                throw new InvalidDataException($"Versión de índice no soportada: {index.Version}.");
            }

            return index;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }
    }

    private void WriteIndex(IndexFile index)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(index, Envelope.JsonOptions);
        try
        {
            AtomicFile.WriteAllBytes(_indexPath, AeadBox.Seal(_keys.IndexKey, json, IndexAad));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }
    }

    private static MediaKind ParseKind(string kind) => kind.ToLowerInvariant() switch
    {
        "photo" => MediaKind.Photo,
        "video" => MediaKind.Video,
        _ => throw new InvalidDataException($"Tipo de archivo desconocido: {kind}."),
    };

    private static VaultItem ToItem(IndexEntry e)
        => new(e.Id, e.Kind, e.MimeType, e.SentAt, e.ReceivedAt, e.SizeBytes, e.Caption, e.SenderKey);

    private sealed record IndexFile(int Version, List<IndexEntry> Entries);

    private sealed record IndexEntry(
        Guid Id,
        MediaKind Kind,
        string MimeType,
        DateTimeOffset SentAt,
        DateTimeOffset ReceivedAt,
        long SizeBytes,
        string? Caption,
        string SenderKey,
        string ItemKey,
        string? EnvelopeHash = null);
}
