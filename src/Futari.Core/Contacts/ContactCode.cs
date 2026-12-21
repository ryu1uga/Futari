using System.Security.Cryptography;
using Futari.Core.Crypto;

namespace Futari.Core.Contacts;

/// <summary>
/// Código de contacto que se copia y se pasa al otro:
///   futari:&lt;clave pública en base64url&gt;
///   futari:&lt;clave pública en base64url&gt;@&lt;dirección en Tailscale&gt;
/// </summary>
public static class ContactCode
{
    private const string Prefix = "futari:";

    public static string Encode(ReadOnlySpan<byte> publicKey, string? address = null)
    {
        var code = Prefix + Base64Url.Encode(publicKey);
        return string.IsNullOrWhiteSpace(address) ? code : $"{code}@{address.Trim()}";
    }

    public static bool TryDecode(string? code, out byte[] publicKey) => TryDecode(code, out publicKey, out _);

    public static bool TryDecode(string? code, out byte[] publicKey, out string? address)
    {
        publicKey = [];
        address = null;
        var text = code?.Trim() ?? string.Empty;
        if (!text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var body = text[Prefix.Length..];
        var at = body.IndexOf('@');
        var keyText = at >= 0 ? body[..at] : body;
        var addressText = at >= 0 ? body[(at + 1)..].Trim() : null;

        if (addressText is not null && !PeerAddress.TryParse(addressText, out _))
        {
            return false;
        }

        try
        {
            var key = Base64Url.Decode(keyText);
            using var _ = Envelope.ImportPublicKey(key);
            publicKey = key;
            address = string.IsNullOrEmpty(addressText) ? null : addressText;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }
}
