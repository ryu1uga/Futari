using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Futari.Core.Crypto;

namespace Futari.Desktop.Security;

/// <summary>
/// Respaldo para PCs sin TPM: DPAPI atado al usuario de Windows. Es más débil que el TPM,
/// porque quien conozca la contraseña del usuario y tenga una copia del perfil podría recuperarlo.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiKeyProtector : IKeyProtector
{
    public const string ProtectorName = "dpapi-user-v1";
    private static readonly byte[] Entropy = Encoding.ASCII.GetBytes("futari/dpapi/v1");

    public string Name => ProtectorName;

    public bool IsHardwareBacked => false;

    public byte[] Protect(ReadOnlySpan<byte> secret)
        => ProtectedData.Protect(secret.ToArray(), Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(ReadOnlySpan<byte> protectedSecret)
        => ProtectedData.Unprotect(protectedSecret.ToArray(), Entropy, DataProtectionScope.CurrentUser);
}
