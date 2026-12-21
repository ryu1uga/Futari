using System.Security.Cryptography;

namespace Futari.Core.Relay;

public static class Mailbox
{
    /// <summary>Id del buzón: primeros 16 bytes del SHA-256 de la clave pública, en hex minúscula (32 caracteres).</summary>
    public static string IdFor(ReadOnlySpan<byte> publicKey)
        => Convert.ToHexString(SHA256.HashData(publicKey).AsSpan(0, 16)).ToLowerInvariant();

    public static bool IsValidId(string? id)
        => id is { Length: 32 } && id.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}
