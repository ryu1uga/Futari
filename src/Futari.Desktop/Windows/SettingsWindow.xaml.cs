using System.Windows;
using Futari.Core.Contacts;
using Futari.Core.Direct;
using Futari.Core.Settings;

namespace Futari.Desktop;

public partial class SettingsWindow : Window
{
    private readonly SettingsStore _store;

    public SettingsWindow(SettingsStore store)
    {
        _store = store;
        InitializeComponent();

        var current = store.Load();
        OwnAddressBox.Text = current.OwnAddress;
        PortBox.Text = current.ListenPort.ToString();
        UrlBox.Text = current.RelayUrl;
        AccessKeyBox.Password = current.AccessKey;
        (current.Mode == DeliveryMode.Relay ? RelayRadio : DirectRadio).IsChecked = true;
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (DirectPanel is null || RelayPanel is null)
        {
            return; // Todavía cargando.
        }

        var direct = DirectRadio.IsChecked == true;
        DirectPanel.Visibility = direct ? Visibility.Visible : Visibility.Collapsed;
        RelayPanel.Visibility = direct ? Visibility.Collapsed : Visibility.Visible;
        ErrorText.Text = string.Empty;
    }

    private void Detect_Click(object sender, RoutedEventArgs e)
    {
        var address = TailscaleAddress.Detect();
        ErrorText.Text = address is null ? "No se encontró Tailscale. Ábrelo, conéctalo y vuelve a intentar." : string.Empty;
        OwnAddressBox.Text = address ?? OwnAddressBox.Text;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var current = _store.Load();

        if (DirectRadio.IsChecked == true)
        {
            var ownAddress = OwnAddressBox.Text.Trim();
            if (ownAddress.Length > 0 && (!PeerAddress.TryParse(ownAddress, out var parsed) || parsed.Port != PeerAddress.DefaultPort))
            {
                ErrorText.Text = "Escribe solo el nombre o la IP de esta PC en Tailscale, sin puerto (el puerto va abajo).";
                return;
            }

            if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1024 or > 65535)
            {
                ErrorText.Text = "El puerto debe ser un número entre 1024 y 65535.";
                return;
            }

            _store.Save(current with { Mode = DeliveryMode.Direct, OwnAddress = ownAddress, ListenPort = port });
            DialogResult = true;
            return;
        }

        var url = UrlBox.Text.Trim();
        var key = AccessKeyBox.Password.Trim();

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            ErrorText.Text = "La dirección debe empezar con https://";
            return;
        }

        if (uri.Scheme == "http" && !uri.IsLoopback)
        {
            ErrorText.Text = "Usa https:// para un relay en internet. http:// solo se permite para pruebas en esta PC.";
            return;
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            ErrorText.Text = "Falta la clave de acceso.";
            return;
        }

        _store.Save(current with { Mode = DeliveryMode.Relay, RelayUrl = url, AccessKey = key });
        DialogResult = true;
    }
}
