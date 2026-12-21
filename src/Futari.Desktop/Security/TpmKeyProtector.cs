using System.Runtime.Versioning;
using System.Security.Cryptography;
using Futari.Core.Crypto;

namespace Futari.Desktop.Security;

/// <summary>
/// Protege el secreto maestro con una clave RSA 2048 que vive dentro del TPM (Microsoft Platform Crypto Provider).
/// La clave privada no se puede exportar: el secreto solo se recupera en esta PC.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TpmKeyProtector : IKeyProtector
{
    public const string ProtectorName = "tpm-rsa2048-v1";
    private const string KeyName = "Futari.MasterWrapKey";
    private static readonly CngProvider PlatformProvider = new("Microsoft Platform Crypto Provider");

    public string Name => ProtectorName;

    public bool IsHardwareBacked => true;

    /// <summary>True si hay un TPM usable. Si no existía la clave de Futari, la crea.</summary>
    public static bool IsAvailable()
    {
        try
        {
            using var key = OpenOrCreateKey();
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    public byte[] Protect(ReadOnlySpan<byte> secret)
    {
        // Cifrar solo necesita la parte pública de la clave del TPM.
        using var key = OpenOrCreateKey();
        using var tpmRsa = new RSACng(key);
        using var rsa = RSA.Create();
        rsa.ImportParameters(tpmRsa.ExportParameters(includePrivateParameters: false));
        return rsa.Encrypt(secret.ToArray(), RSAEncryptionPadding.OaepSHA1);
    }

    public byte[] Unprotect(ReadOnlySpan<byte> protectedSecret)
    {
        if (!CngKey.Exists(KeyName, PlatformProvider))
        {
            throw new CryptographicException("No se encontró la clave de Futari en el TPM de esta PC.");
        }

        using var key = CngKey.Open(KeyName, PlatformProvider);
        using var rsa = new RSACng(key);
        return rsa.Decrypt(protectedSecret.ToArray(), RSAEncryptionPadding.OaepSHA1);
    }

    private static CngKey OpenOrCreateKey()
    {
        if (CngKey.Exists(KeyName, PlatformProvider))
        {
            return CngKey.Open(KeyName, PlatformProvider);
        }

        var parameters = new CngKeyCreationParameters
        {
            Provider = PlatformProvider,
            ExportPolicy = CngExportPolicies.None,
            KeyUsage = CngKeyUsages.Decryption,
        };
        parameters.Parameters.Add(new CngProperty("Length", BitConverter.GetBytes(2048), CngPropertyOptions.None));
        return CngKey.Create(CngAlgorithm.Rsa, KeyName, parameters);
    }
}
