using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Futari.Core;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Direct;
using Futari.Core.Relay;
using Futari.Core.Settings;
using Futari.Core.Vault;
using Futari.Desktop.Interop;

namespace Futari.Desktop;

public partial class MainWindow : Window
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    private readonly DeviceKeyStore _keys;
    private readonly IVault _vault;
    private readonly ContactBook _contacts;
    private readonly SettingsStore _settings;
    private readonly Outbox _outbox;
    private readonly DirectDelivery _direct;
    private readonly DispatcherTimer _syncTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private InboxServer? _server;
    private string _inboxState = string.Empty;
    private bool _ownDialogOpen;
    private bool _busy;

    public MainWindow(DeviceKeyStore keys, IVault vault, ContactBook contacts, SettingsStore settings, Outbox outbox)
    {
        _keys = keys;
        _vault = vault;
        _contacts = contacts;
        _settings = settings;
        _outbox = outbox;
        _direct = new DirectDelivery(keys, vault, contacts, outbox, new DirectClient());
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            // Excluye la ventana de capturas, grabaciones y compartir pantalla.
            if (!CaptureProtection.ExcludeFromCapture(new WindowInteropHelper(this).Handle))
            {
                MessageBox.Show(
                    "No se pudo activar el bloqueo de capturas (requiere Windows 10 2004 o superior).",
                    "Futari",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        };

        Deactivated += (_, _) =>
        {
            if (!_ownDialogOpen)
            {
                ShowPrivacyCover();
            }
        };
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
            {
                ShowPrivacyCover();
            }
        };

        _syncTimer.Tick += async (_, _) => await SyncAsync(silent: true);

        Loaded += async (_, _) =>
        {
            await ApplySettingsAsync();
            _syncTimer.Start();
        };

        Closed += async (_, _) =>
        {
            _syncTimer.Stop();
            if (_server is not null)
            {
                await _server.DisposeAsync();
            }
        };
    }

    // ---------- Modo de entrega ----------

    /// <summary>Arranca o detiene el buzón de entrada según el modo elegido en Ajustes.</summary>
    private async Task ApplySettingsAsync()
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
            _server = null;
        }

        var settings = _settings.Load();
        if (settings.Mode == DeliveryMode.Direct)
        {
            try
            {
                var server = new InboxServer(settings.ListenPort, OnEnvelopeReceivedAsync);
                server.Problem += message => Dispatcher.InvokeAsync(() => ActivityText.Text = $"Problema al recibir: {message}");
                server.Start();
                _server = server;
                _inboxState = $"escuchando en el puerto {settings.ListenPort}";
            }
            catch (SocketException ex)
            {
                _inboxState = $"no se pudo abrir el puerto {settings.ListenPort}";
                ShowWarning($"No se pudo abrir el puerto {settings.ListenPort} para recibir.\n\n{ex.Message}\n\nCambia el puerto en Ajustes.");
            }
        }
        else
        {
            _inboxState = string.Empty;
        }

        await RefreshAsync(SelectedId());
        await SyncAsync(silent: true);
    }

    private async Task<DeliveryStatus> OnEnvelopeReceivedAsync(byte[] envelope, CancellationToken ct)
    {
        var (status, item) = await _direct.ReceiveAsync(envelope, ct);

        await Dispatcher.InvokeAsync(async () =>
        {
            if (item is not null)
            {
                var from = _contacts.FindByPublicKey(item.SenderKey)?.Name ?? "un contacto";
                ActivityText.Text = $"Recibiste {(item.Kind == MediaKind.Video ? "un video" : "una foto")} de {from}";
                await RefreshAsync(SelectedId());
            }
            else if (status == DeliveryStatus.UnknownSender)
            {
                ActivityText.Text = "Alguien que no está en tus contactos intentó enviarte algo (rechazado)";
            }
        }).Task.Unwrap();

        return status;
    }

    // ---------- Enviar ----------

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        var settings = _settings.Load();
        if (settings.Mode == DeliveryMode.Relay && !settings.IsRelayConfigured)
        {
            ShowInfo("Primero configura el relay en Ajustes.");
            return;
        }

        if (_contacts.List().Count == 0)
        {
            ShowInfo("Primero agrega a la persona en Contactos.");
            return;
        }

        var dialog = new SendWindow(_contacts.List()) { Owner = this };
        if (WithOwnDialog(dialog.ShowDialog) != true || dialog.Recipient is not { } recipient)
        {
            return;
        }

        if (settings.Mode == DeliveryMode.Direct && string.IsNullOrWhiteSpace(recipient.Address))
        {
            ShowInfo($"{recipient.Name} no tiene dirección de Tailscale. Los archivos quedarán en cola hasta que la agregues en Contactos.");
        }

        await RunBusyAsync(async () =>
        {
            var errors = new List<string>();
            FlushResult? last = null;
            var sent = 0;

            foreach (var file in dialog.Files)
            {
                ActivityText.Text = $"Cifrando y enviando {sent + 1} de {dialog.Files.Count}...";
                try
                {
                    MediaTypes.TryDetect(file, out var kind, out var mime);
                    var media = await File.ReadAllBytesAsync(file);
                    try
                    {
                        var metadata = new EnvelopeMetadata(kind, mime, DateTimeOffset.UtcNow, dialog.Caption);
                        if (settings.Mode == DeliveryMode.Direct)
                        {
                            last = await _direct.SendAsync(recipient, metadata, media);
                        }
                        else
                        {
                            await CreateRelayMessenger(settings).SendAsync(recipient, metadata, media);
                        }

                        sent++;
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(media);
                    }
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException or RelayException or TaskCanceledException)
                {
                    errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
                }
            }

            ActivityText.Text = last is { StillPending: > 0 }
                ? $"{recipient.Name} no está en línea. {last.StillPending} archivo(s) en cola; se enviarán solos."
                : sent > 0 ? $"Enviado(s) a {recipient.Name}: {sent}" : string.Empty;

            if (last is { Refused.Count: > 0 })
            {
                errors.AddRange(last.Refused);
            }

            if (errors.Count > 0)
            {
                ShowWarning("Hubo problemas con algunos archivos:\n\n" + string.Join('\n', errors));
            }

            UpdateStatus();
        });
    }

    // ---------- Sincronizar ----------

    private async void Sync_Click(object sender, RoutedEventArgs e) => await SyncAsync(silent: false);

    /// <summary>Directo: reintenta la cola de salida. Relay: descarga lo pendiente.</summary>
    private async Task SyncAsync(bool silent)
    {
        if (_busy)
        {
            return;
        }

        var settings = _settings.Load();
        if (settings.Mode == DeliveryMode.Direct)
        {
            await RunBusyAsync(async () =>
            {
                var result = await _direct.FlushAsync();
                if (result.Delivered > 0)
                {
                    ActivityText.Text = $"Se entregaron {result.Delivered} archivo(s) pendientes";
                }
                else if (!silent)
                {
                    ActivityText.Text = result.StillPending > 0
                        ? $"{result.StillPending} en cola. Sin conexión con: {string.Join(", ", result.Offline.Distinct())}"
                        : "No hay nada pendiente por enviar";
                }

                if (result.Refused.Count > 0)
                {
                    ShowWarning("El otro dispositivo rechazó algunos archivos:\n\n" + string.Join('\n', result.Refused));
                }

                UpdateStatus();
            });
            return;
        }

        if (!settings.IsRelayConfigured)
        {
            if (!silent)
            {
                ShowInfo("Primero configura el relay en Ajustes.");
            }

            return;
        }

        await RunBusyAsync(async () =>
        {
            ActivityText.Text = "Buscando novedades...";
            try
            {
                var result = await CreateRelayMessenger(settings).ReceiveAsync();
                ActivityText.Text = result.Imported.Count > 0
                    ? $"Recibido(s): {result.Imported.Count}"
                    : silent ? string.Empty : "No hay nada nuevo";

                if (result.Imported.Count > 0)
                {
                    await RefreshAsync(SelectedId());
                }

                if (!silent && result.UnknownSenderFingerprints.Count > 0)
                {
                    ShowWarning(
                        "Hay archivos de remitentes que no están en tus contactos. Quedan en el relay por si los agregas:\n\n" +
                        string.Join('\n', result.UnknownSenderFingerprints));
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or RelayException or TaskCanceledException)
            {
                ActivityText.Text = "Sin conexión con el relay";
                if (!silent)
                {
                    ShowWarning($"No se pudo conectar con el relay.\n\n{ex.Message}");
                }
            }
        });
    }

    private Messenger CreateRelayMessenger(FutariSettings settings)
        => new(_keys, _vault, _contacts, new HttpRelayClient(Http, settings.RelayUrl, settings.AccessKey));

    // ---------- Ver y borrar ----------

    private async Task RefreshAsync(Guid? select = null)
    {
        var items = await _vault.ListAsync();
        var names = _contacts.List().ToDictionary(c => c.PublicKey, c => c.Name);
        ItemsList.ItemsSource = items
            .Select(i => new ItemRow(i, names.GetValueOrDefault(i.SenderKey, "contacto eliminado")))
            .ToList();

        if (select is { } id)
        {
            ItemsList.SelectedItem = ItemsList.Items.Cast<ItemRow>().FirstOrDefault(r => r.Item.Id == id);
        }

        UpdateStatus(items.Count);
    }

    private int _itemCount;

    private void UpdateStatus(int? itemCount = null)
    {
        _itemCount = itemCount ?? _itemCount;
        var protection = _keys.Protector.IsHardwareBacked ? "TPM" : "DPAPI (sin TPM)";
        var mode = _settings.Load().Mode == DeliveryMode.Direct
            ? $"Directo por Tailscale ({_inboxState}) · en cola: {_outbox.CountAll()}"
            : "Relay";
        StatusText.Text = $"{mode}   ·   Protección: {protection}   ·   Huella: {_keys.Fingerprint}   ·   {_itemCount} archivo(s)";
    }

    private Guid? SelectedId() => (ItemsList.SelectedItem as ItemRow)?.Item.Id;

    private async void ItemsList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        ClearViewer();
        DeleteButton.IsEnabled = ItemsList.SelectedItem is ItemRow;

        if (ItemsList.SelectedItem is not ItemRow row)
        {
            ViewerMessage.Text = "Elige un recuerdo de la lista";
            return;
        }

        if (row.Item.Kind == MediaKind.Video)
        {
            ViewerMessage.Text = "Los videos se podrán ver en la próxima versión.";
            return;
        }

        byte[]? bytes = null;
        try
        {
            bytes = await _vault.OpenAsync(row.Item.Id);
            if (!ReferenceEquals(ItemsList.SelectedItem, row))
            {
                return; // La selección cambió mientras se descifraba.
            }

            Viewer.Source = DecodeImage(bytes);
            ViewerMessage.Text = string.Empty;
        }
        catch (Exception ex) when (ex is CryptographicException or NotSupportedException or FileFormatException or IOException)
        {
            ViewerMessage.Text = $"No se pudo mostrar este archivo.\n{ex.Message}";
        }
        finally
        {
            if (bytes is not null)
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not ItemRow row)
        {
            return;
        }

        var answer = WithOwnDialog(() => MessageBox.Show(
            this,
            $"¿Eliminar \"{row.Title}\" para siempre?\n\nNo se puede deshacer.",
            "Futari",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No));

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        ClearViewer();
        await _vault.DeleteAsync(row.Item.Id);
        await RefreshAsync();
    }

    // ---------- Contactos y ajustes ----------

    private async void Contacts_Click(object sender, RoutedEventArgs e)
    {
        WithOwnDialog(new ContactsWindow(_contacts, _keys, _settings, _outbox) { Owner = this }.ShowDialog);
        await RefreshAsync(SelectedId());
        await SyncAsync(silent: true);
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (WithOwnDialog(new SettingsWindow(_settings) { Owner = this }.ShowDialog) == true)
        {
            await ApplySettingsAsync();
        }
    }

    // ---------- Utilidades ----------

    private async Task RunBusyAsync(Func<Task> action)
    {
        _busy = true;
        SyncButton.IsEnabled = false;
        try
        {
            await action();
        }
        finally
        {
            _busy = false;
            SyncButton.IsEnabled = true;
        }
    }

    /// <summary>Los diálogos propios de Futari no activan la cubierta de privacidad.</summary>
    private T WithOwnDialog<T>(Func<T> show)
    {
        _ownDialogOpen = true;
        try
        {
            return show();
        }
        finally
        {
            _ownDialogOpen = false;
        }
    }

    private void ShowInfo(string message)
        => WithOwnDialog(() => MessageBox.Show(this, message, "Futari", MessageBoxButton.OK, MessageBoxImage.Information));

    private void ShowWarning(string message)
        => WithOwnDialog(() => MessageBox.Show(this, message, "Futari", MessageBoxButton.OK, MessageBoxImage.Warning));

    private void ShowPrivacyCover() => PrivacyCover.Visibility = Visibility.Visible;

    private void PrivacyCover_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => PrivacyCover.Visibility = Visibility.Collapsed;

    private void ClearViewer()
    {
        Viewer.Source = null;
        ViewerMessage.Text = string.Empty;
    }

    private static BitmapSource DecodeImage(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var angle = CameraRotation(frame);
        BitmapSource image = angle == 0 ? frame : new TransformedBitmap(frame, new RotateTransform(angle));
        image.Freeze();
        return image;
    }

    /// <summary>Los celulares guardan el JPEG sin girar y anotan aparte cómo estaba la cámara; WPF no lo aplica solo.</summary>
    private static double CameraRotation(BitmapFrame frame)
    {
        if (frame.Decoder is not JpegBitmapDecoder)
        {
            return 0;
        }

        try
        {
            return (frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") switch
            {
                (ushort)3 => 180,
                (ushort)6 => 90,
                (ushort)8 => 270,
                _ => 0,
            };
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException or IOException)
        {
            return 0; // Sin datos de orientación legibles se muestra tal cual.
        }
    }
}
