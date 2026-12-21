using Futari.Core.Contacts;

namespace Futari.Core.Settings;

public enum DeliveryMode
{
    /// <summary>Las PCs se entregan los sobres directamente por Tailscale.</summary>
    Direct,

    /// <summary>Los sobres pasan por un relay en un servidor.</summary>
    Relay,
}

public sealed record FutariSettings(
    DeliveryMode Mode = DeliveryMode.Direct,
    string OwnAddress = "",
    int ListenPort = PeerAddress.DefaultPort,
    string RelayUrl = "",
    string AccessKey = "")
{
    public bool IsRelayConfigured =>
        Uri.TryCreate(RelayUrl, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(AccessKey);

    /// <summary>Dirección que va dentro de tu código de contacto (con el puerto si no es el predeterminado).</summary>
    public string? OwnAddressForCode =>
        string.IsNullOrWhiteSpace(OwnAddress)
            ? null
            : new PeerAddress(OwnAddress.Trim(), ListenPort).ToString();
}
