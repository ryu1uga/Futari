using Futari.Core.Vault;

namespace Futari.Desktop;

/// <summary>Fila de la lista. Es pública porque el binding de WPF solo lee propiedades de tipos públicos.</summary>
/// <param name="peerName">Nombre del contacto, o null si ya no está en la lista.</param>
public sealed class ItemRow(VaultItem item, string? peerName)
{
    public VaultItem Item { get; } = item;

    public string PeerName { get; } = peerName ?? "contacto eliminado";

    public string Title => Item.SentAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    public string Subtitle
    {
        get
        {
            var kind = (Item.Kind == MediaKind.Video ? "Video" : "Foto") + (Item.Spoiler ? " (spoiler)" : string.Empty);
            var text = Item.Sent is { } status
                ? $"{kind} para {PeerName}, {status.Describe(peerName is not null)}"
                : $"{kind} de {PeerName}";
            return string.IsNullOrWhiteSpace(Item.Caption) ? text : $"{text} · {Item.Caption}";
        }
    }
}
