using Futari.Core.Vault;

namespace Futari.Desktop;

/// <summary>Fila de la lista. Es pública porque el binding de WPF solo lee propiedades de tipos públicos.</summary>
public sealed class ItemRow(VaultItem item, string senderName)
{
    public VaultItem Item { get; } = item;

    public string Title => Item.SentAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    public string Subtitle
    {
        get
        {
            var kind = Item.Kind == MediaKind.Video ? "Video" : "Foto";
            var text = $"{kind} de {senderName}";
            return string.IsNullOrWhiteSpace(Item.Caption) ? text : $"{text} · {Item.Caption}";
        }
    }
}
