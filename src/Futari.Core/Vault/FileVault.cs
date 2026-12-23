using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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

    public async Task<ImportOutcome> ImportEnvelopeAsync(byte[] envelope, ContactBook contacts, CancellationToken ct = default)
    {
        var opened = Envelope.Open(_keys.PrivateKey, envelope);
        var senderKey = Base64Url.Encode(opened.SenderPublicKey);
        try
        {
            if (contacts.FindByPublicKey(senderKey) is null)
            {
                throw new UnknownSenderException(Envelope.Fingerprint(opened.SenderPublicKey));
            }

            if (opened.Metadata.Kind == DeleteRequest.Kind)
            {
                var deleted = await DeleteReceivedAsync(senderKey, DeleteRequest.ReadMessageId(opened.Media), ct);
                return new ImportOutcome(null, false, deleted, senderKey);
            }

            var messageId = Envelope.MessageId(envelope);
            await _lock.WaitAsync(ct);
            try
            {
                var index = ReadIndex();

                // Si la red se cortó antes de confirmar, el remitente reintenta el mismo sobre: no se duplica.
                if (index.Entries.FirstOrDefault(e => e.Sent is null && e.EnvelopeHash == messageId) is { } existing)
                {
                    return new ImportOutcome(ToItem(existing), false, false, senderKey);
                }

                // Ya se borró, aquí o a pedido del remitente: un sobre repetido no lo trae de vuelta.
                if (index.Deleted?.Contains(DeletedKey(senderKey, messageId)) == true)
                {
                    return new ImportOutcome(null, false, false, senderKey);
                }

                var item = AddEntry(index, opened.Metadata, opened.Media, senderKey, messageId, sent: null);
                return new ImportOutcome(item, true, false, senderKey);
            }
            finally
            {
                _lock.Release();
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(opened.Media);
        }
    }

    public async Task<VaultItem> AddSentAsync(string recipientKey, EnvelopeMetadata metadata, byte[] media, string messageId, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return AddEntry(ReadIndex(), metadata, media, recipientKey, messageId, SentStatus.Pending);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SetSentStatusAsync(string messageId, SentStatus status, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var index = ReadIndex();
            var position = index.Entries.FindIndex(e => e.Sent is not null && e.EnvelopeHash == messageId);
            if (position >= 0)
            {
                index.Entries[position] = index.Entries[position] with { Sent = status };
                WriteIndex(index);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RemoveSentAsync(string messageId, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var index = ReadIndex();
            RemoveEntries(index, e => e.Sent is not null && e.EnvelopeHash == messageId);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Borra algo recibido porque lo pide quien lo envió. Solo alcanza a lo que envió esa misma persona.
    /// Se anota aunque todavía no haya llegado, para no guardarlo si llega después.
    /// </summary>
    private async Task<bool> DeleteReceivedAsync(string senderKey, string messageId, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var index = Remember(ReadIndex(), senderKey, messageId);
            return RemoveEntries(index, e => e.Sent is null && e.PeerKey == senderKey && e.EnvelopeHash == messageId);
        }
        finally
        {
            _lock.Release();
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
            if (index.Entries.FirstOrDefault(e => e.Id == itemId) is { Sent: null, EnvelopeHash: { } messageId } received)
            {
                index = Remember(index, received.PeerKey, messageId);
            }

            RemoveEntries(index, e => e.Id == itemId);
        }
        finally
        {
            _lock.Release();
        }
    }

    // ---------- Se llaman con _lock tomado ----------

    private VaultItem AddEntry(IndexFile index, EnvelopeMetadata metadata, byte[] media, string peerKey, string messageId, SentStatus? sent)
    {
        var kind = ParseKind(metadata.Kind);
        var id = Guid.NewGuid();
        var itemKey = RandomNumberGenerator.GetBytes(AeadBox.KeySize);
        try
        {
            var entry = new IndexEntry(
                id,
                kind,
                metadata.MimeType,
                metadata.SentAt,
                DateTimeOffset.UtcNow,
                media.LongLength,
                metadata.Caption,
                peerKey,
                Convert.ToBase64String(itemKey),
                messageId,
                sent,
                metadata.Spoiler);

            AtomicFile.WriteAllBytes(ItemPath(id), AeadBox.Seal(itemKey, media, id.ToByteArray()));
            index.Entries.Add(entry);
            WriteIndex(index);
            return ToItem(entry);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(itemKey);
        }
    }

    /// <summary>Guarda el índice y luego borra los archivos. Devuelve true si había algo que borrar.</summary>
    private bool RemoveEntries(IndexFile index, Predicate<IndexEntry> match)
    {
        var removed = index.Entries.FindAll(match);
        index.Entries.RemoveAll(match);

        // Primero se quita la clave del índice: sin ella el archivo ya no se puede descifrar.
        WriteIndex(index);
        foreach (var entry in removed)
        {
            File.Delete(ItemPath(entry.Id));
        }

        return removed.Count > 0;
    }

    private static IndexFile Remember(IndexFile index, string senderKey, string messageId)
    {
        var deleted = index.Deleted ?? [];
        var key = DeletedKey(senderKey, messageId);
        if (!deleted.Contains(key))
        {
            deleted.Add(key);
        }

        return index with { Deleted = deleted };
    }

    private static string DeletedKey(string senderKey, string messageId) => $"{senderKey}|{messageId}";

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
        => new(e.Id, e.Kind, e.MimeType, e.SentAt, e.ReceivedAt, e.SizeBytes, e.Caption, e.PeerKey, e.EnvelopeHash, e.Sent, e.Spoiler);

    /// <param name="Deleted">Envíos recibidos que ya se borraron, para no volver a guardarlos.</param>
    private sealed record IndexFile(int Version, List<IndexEntry> Entries, List<string>? Deleted = null);

    private sealed record IndexEntry(
        Guid Id,
        MediaKind Kind,
        string MimeType,
        DateTimeOffset SentAt,
        DateTimeOffset ReceivedAt,
        long SizeBytes,
        string? Caption,
        // El nombre en el archivo se conserva para poder leer bóvedas de versiones anteriores.
        [property: JsonPropertyName("senderKey")] string PeerKey,
        string ItemKey,
        string? EnvelopeHash = null,
        SentStatus? Sent = null,
        bool Spoiler = false);
}
