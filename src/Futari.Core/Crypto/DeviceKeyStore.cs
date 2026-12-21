using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Futari.Core.Crypto;

/// <summary>
/// Claves de esta PC. Un secreto maestro aleatorio se protege con el TPM (o DPAPI) y de él se derivan:
/// la clave que cifra la clave privada P-256 del dispositivo y la clave del índice de la bóveda.
/// Nada de esto sirve en otra PC, porque el secreto maestro solo se puede desproteger aquí.
/// </summary>
public sealed class DeviceKeyStore : IDisposable
{
    private const int FileVersion = 1;
    private static readonly byte[] DeviceKeyInfo = Encoding.ASCII.GetBytes("futari/device-key/v1");
    private static readonly byte[] IndexKeyInfo = Encoding.ASCII.GetBytes("futari/index/v1");

    private readonly byte[] _indexKey;

    private DeviceKeyStore(ECDiffieHellman privateKey, byte[] publicKey, byte[] indexKey, IKeyProtector protector)
    {
        PrivateKey = privateKey;
        PublicKey = publicKey;
        _indexKey = indexKey;
        Protector = protector;
    }

    public ECDiffieHellman PrivateKey { get; }

    /// <summary>Clave pública P-256 sin comprimir (65 bytes). Es la que ella registra en su app.</summary>
    public byte[] PublicKey { get; }

    public IKeyProtector Protector { get; }

    public string Fingerprint => Envelope.Fingerprint(PublicKey);

    public string PublicKeyBase64Url => Base64Url.Encode(PublicKey);

    /// <summary>Clave de contacto para compartir: "futari:" + clave pública.</summary>
    public string ContactCode => Contacts.ContactCode.Encode(PublicKey);

    internal ReadOnlySpan<byte> IndexKey => _indexKey;

    /// <summary>Deriva una clave de almacenamiento para un propósito concreto (contactos, ajustes).</summary>
    internal byte[] StorageKey(string purpose)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, _indexKey, AeadBox.KeySize, info: Encoding.ASCII.GetBytes(purpose));

    /// <summary>Nombre del protector usado por un device.json existente, o null si todavía no existe.</summary>
    public static string? ReadProtectorName(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var file = JsonSerializer.Deserialize<DeviceFile>(File.ReadAllBytes(path), Envelope.JsonOptions);
        return file?.Protector;
    }

    public static DeviceKeyStore LoadOrCreate(string path, IKeyProtector protector)
        => File.Exists(path) ? Load(path, protector) : Create(path, protector);

    private static DeviceKeyStore Create(string path, IKeyProtector protector)
    {
        var master = RandomNumberGenerator.GetBytes(AeadBox.KeySize);
        var deviceKeyKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, AeadBox.KeySize, info: DeviceKeyInfo);
        var indexKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, AeadBox.KeySize, info: IndexKeyInfo);

        var privateKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var pkcs8 = privateKey.ExportPkcs8PrivateKey();
        var publicKey = Envelope.ExportPublicKey(privateKey);

        try
        {
            var file = new DeviceFile(
                FileVersion,
                protector.Name,
                Convert.ToBase64String(protector.Protect(master)),
                Convert.ToBase64String(publicKey),
                Convert.ToBase64String(AeadBox.Seal(deviceKeyKey, pkcs8, publicKey)),
                DateTimeOffset.UtcNow);

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            AtomicFile.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(file, Envelope.JsonOptions));
            return new DeviceKeyStore(privateKey, publicKey, indexKey, protector);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(master);
            CryptographicOperations.ZeroMemory(deviceKeyKey);
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    private static DeviceKeyStore Load(string path, IKeyProtector protector)
    {
        var file = JsonSerializer.Deserialize<DeviceFile>(File.ReadAllBytes(path), Envelope.JsonOptions)
            ?? throw new InvalidDataException("device.json vacío o dañado.");

        if (file.Version != FileVersion)
        {
            throw new InvalidDataException($"Versión de device.json no soportada: {file.Version}.");
        }

        if (!string.Equals(file.Protector, protector.Name, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Esta bóveda se protegió con '{file.Protector}', no con '{protector.Name}'.");
        }

        var master = protector.Unprotect(Convert.FromBase64String(file.WrappedMasterKey));
        var deviceKeyKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, AeadBox.KeySize, info: DeviceKeyInfo);
        var indexKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, AeadBox.KeySize, info: IndexKeyInfo);
        var publicKey = Convert.FromBase64String(file.PublicKey);
        byte[]? pkcs8 = null;

        try
        {
            pkcs8 = AeadBox.Open(deviceKeyKey, Convert.FromBase64String(file.EncryptedPrivateKey), publicKey);
            var privateKey = ECDiffieHellman.Create();
            privateKey.ImportPkcs8PrivateKey(pkcs8, out _);

            if (!CryptographicOperations.FixedTimeEquals(Envelope.ExportPublicKey(privateKey), publicKey))
            {
                throw new CryptographicException("La clave privada no corresponde a la clave pública guardada.");
            }

            return new DeviceKeyStore(privateKey, publicKey, indexKey, protector);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(master);
            CryptographicOperations.ZeroMemory(deviceKeyKey);
            if (pkcs8 is not null)
            {
                CryptographicOperations.ZeroMemory(pkcs8);
            }
        }
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_indexKey);
        PrivateKey.Dispose();
    }

    private sealed record DeviceFile(
        int Version,
        string Protector,
        string WrappedMasterKey,
        string PublicKey,
        string EncryptedPrivateKey,
        DateTimeOffset CreatedAt);
}
