using Futari.Core.Crypto;

namespace Futari.Core.Contacts;

/// <summary>
/// Persona de confianza. <see cref="PublicKey"/> es su clave pública P-256 en base64url.
/// <see cref="Address"/> es su PC en Tailscale ("host" o "host:puerto"), para la entrega directa.
/// </summary>
public sealed record Contact(Guid Id, string Name, string PublicKey, DateTimeOffset AddedAt, string? Address = null)
{
    public string Fingerprint => Envelope.Fingerprint(Base64Url.Decode(PublicKey));

    public string AddressText => string.IsNullOrWhiteSpace(Address) ? "sin dirección" : Address;
}
