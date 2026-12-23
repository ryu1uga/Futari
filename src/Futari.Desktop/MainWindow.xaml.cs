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
using Futari.Desktop.Video;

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
    private readonly MemoryVideoPlayer _player = new();
    private InboxServer? _server;
    private string _inboxState = string.Empty;
    private bool _ownDialogOpen;
    private bool _busy;
    private bool _videoShown;
    private bool _videoEnded;
    private bool _updatingSeek;
    private bool _refreshing;
    private Guid? _revealedId;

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

        // BeginInvoke y no Invoke: VLC espera a que sus eventos terminen y se bloquearía.
        _player.Progress += (time, length) => Dispatcher.BeginInvoke(() => ShowProgress(time, length));
        _player.Ended += () => Dispatcher.BeginInvoke(OnVideoEnded);
        _player.Failed += () => Dispatcher.BeginInvoke(() => HideVideo("No se pudo reproducir este video."));

        _syncTimer.Tick += async (_, _) => await SyncAsync(silent: true);

        Loaded += async (_, _) =>
        {
            await ApplySettingsAsync();
            _syncTimer.Start();
        };

        Closed += async (_, _) =>
        {
            _syncTimer.Stop();
            await _player.StopAsync();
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
        var (status, outcome) = await _direct.ReceiveAsync(envelope, ct);

        await Dispatcher.InvokeAsync(async () =>
        {
            if (outcome is { IsNew: true, Item: { } item })
            {
                ActivityText.Text = $"Recibiste {(item.Kind == MediaKind.Video ? "un video" : "una foto")} de {NameOf(item.PeerKey)}";
                await RefreshAsync(SelectedId());
            }
            else if (outcome is { DeletedBySender: true })
            {
                ActivityText.Text = $"{NameOf(outcome.SenderKey)} borró algo que te había enviado";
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
                        var metadata = new EnvelopeMetadata(kind, mime, DateTimeOffset.UtcNow, dialog.Caption, dialog.Spoiler);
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

            await RefreshAsync(SelectedId());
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
                if (result.Deleted > 0)
                {
                    ActivityText.Text = $"Se borraron para los dos {result.Deleted} archivo(s)";
                }
                else if (result.Delivered > 0)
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

                if (result.Delivered + result.Deleted + result.Refused.Count > 0)
                {
                    await RefreshAsync(SelectedId());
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

                if (result.DeletedBy.Count > 0)
                {
                    ActivityText.Text = $"{string.Join(", ", result.DeletedBy.Distinct().Select(NameOf))} borró algo que te había enviado";
                }

                if (result.Imported.Count + result.DeletedBy.Count > 0)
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
        var shown = SelectedId();

        // Si sigue elegido lo mismo, no se vuelve a abrir: un video en curso empezaría de nuevo.
        _refreshing = true;
        ItemsList.ItemsSource = items
            .Where(i => i.IsSent == (SentTab.IsChecked == true))
            .Select(i => new ItemRow(i, names.GetValueOrDefault(i.PeerKey)))
            .ToList();
        ItemsList.SelectedItem = ItemsList.Items.Cast<ItemRow>().FirstOrDefault(r => r.Item.Id == select);
        _refreshing = false;

        if (SelectedId() != shown)
        {
            _ = ShowSelectedAsync();
        }

        ReceivedTab.Content = $"Recibidos ({items.Count(i => !i.IsSent)})";
        SentTab.Content = $"Enviados ({items.Count(i => i.IsSent)})";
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

    private string NameOf(string publicKey) => _contacts.FindByPublicKey(publicKey)?.Name ?? "un contacto";

    private async void Folder_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            await RefreshAsync();
        }
    }

    private Guid? SelectedId() => (ItemsList.SelectedItem as ItemRow)?.Item.Id;

    private async void ItemsList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!_refreshing)
        {
            await ShowSelectedAsync();
        }
    }

    private async Task ShowSelectedAsync()
    {
        ClearViewer();
        DeleteButton.IsEnabled = ItemsList.SelectedItem is ItemRow;

        if (ItemsList.SelectedItem is not ItemRow row)
        {
            ViewerMessage.Text = "Elige un recuerdo de la lista";
            return;
        }

        // El permiso vale mientras siga elegido: al volver a él, aparece tapado otra vez.
        var revealed = _revealedId == row.Item.Id;
        _revealedId = null;
        if (row.Item.Spoiler && !revealed)
        {
            SpoilerHint.Text = row.Item.Kind == MediaKind.Video ? "Presiona para ver el video" : "Presiona para ver la foto";
            SpoilerCover.Visibility = Visibility.Visible;
            return;
        }

        if (row.Item.Kind == MediaKind.Video)
        {
            await PlayVideoAsync(row);
            return;
        }

        byte[]? bytes = null;
        try
        {
            bytes = await _vault.OpenAsync(row.Item.Id);
            if (SelectedId() != row.Item.Id)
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

    private async void Spoiler_Click(object sender, RoutedEventArgs e)
    {
        _revealedId = SelectedId();
        await ShowSelectedAsync();
    }

    // ---------- Video ----------

    private async Task PlayVideoAsync(ItemRow row)
    {
        ViewerMessage.Text = "Descifrando video...";
        try
        {
            var video = await _vault.OpenAsync(row.Item.Id);
            if (SelectedId() != row.Item.Id)
            {
                CryptographicOperations.ZeroMemory(video);
                return;
            }

            // Hay que mostrar la superficie y dejar que se cree antes de dársela a VLC.
            _videoShown = true;
            _videoEnded = false;
            VideoArea.Visibility = PrivacyCover.IsVisible ? Visibility.Hidden : Visibility.Visible;
            VideoControls.Visibility = Visibility.Visible;
            UpdateLayout();
            await _player.PlayAsync(video, VideoArea.Handle, () => SelectedId() == row.Item.Id);

            if (SelectedId() == row.Item.Id)
            {
                ViewerMessage.Text = string.Empty;
                PlayButton.Content = "Pausar";
                if (PrivacyCover.IsVisible)
                {
                    PauseVideo();
                }
            }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or InvalidOperationException or KeyNotFoundException
            or DllNotFoundException or LibVLCSharp.Shared.VLCException)
        {
            if (SelectedId() == row.Item.Id)
            {
                HideVideo($"No se pudo reproducir este video.\n{ex.Message}");
            }
        }
    }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_videoEnded)
        {
            // Al terminar, VLC suelta el video: se vuelve a descifrar.
            if (ItemsList.SelectedItem is ItemRow row)
            {
                await PlayVideoAsync(row);
            }
        }
        else if (_player.IsPlaying)
        {
            PauseVideo();
        }
        else
        {
            _player.Resume();
            PlayButton.Content = "Pausar";
        }
    }

    private void PauseVideo()
    {
        _player.Pause();
        PlayButton.Content = "Seguir";
    }

    private void OnVideoEnded()
    {
        _videoEnded = true;
        PlayButton.Content = "Repetir";
    }

    private void ShowProgress(long time, long length)
    {
        if (!_videoShown || length <= 0)
        {
            return;
        }

        if (PrivacyCover.IsVisible && _player.IsPlaying)
        {
            PauseVideo(); // La ventana perdió el foco mientras el video arrancaba.
        }

        if (VideoSeek.IsMouseCaptureWithin)
        {
            return; // Se está arrastrando la barra.
        }

        _updatingSeek = true;
        VideoSeek.Maximum = length;
        VideoSeek.Value = time;
        _updatingSeek = false;
        VideoTime.Text = $"{Format(time)} / {Format(length)}";

        static string Format(long milliseconds) => TimeSpan.FromMilliseconds(milliseconds).ToString(@"m\:ss");
    }

    private void VideoSeek_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_updatingSeek && !_videoEnded)
        {
            _player.Seek((long)e.NewValue);
        }
    }

    private void Volume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => _player.Volume = (int)Math.Round(e.NewValue);

    private void HideVideo(string message)
    {
        _videoShown = false;
        VideoArea.Visibility = Visibility.Hidden;
        VideoControls.Visibility = Visibility.Collapsed;
        ViewerMessage.Text = message;
        _ = _player.StopAsync();
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not ItemRow row)
        {
            return;
        }

        var contact = _contacts.FindByPublicKey(row.Item.PeerKey);
        if (row.Item is { IsSent: true, MessageId: { } messageId } && contact is not null)
        {
            var choice = WithOwnDialog(() => MessageBox.Show(
                this,
                $"¿Borrarlo también en el dispositivo de {contact.Name}?\n\n" +
                "Sí: se borra para los dos.\nNo: se borra solo tu copia.\n\nNo se puede deshacer.",
                "Futari",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning,
                MessageBoxResult.Cancel));

            if (choice == MessageBoxResult.Yes)
            {
                await DeleteForBothAsync(contact, messageId);
                return;
            }

            if (choice != MessageBoxResult.No)
            {
                return;
            }
        }
        else if (WithOwnDialog(() => MessageBox.Show(
            this,
            $"¿Eliminar \"{row.Title}\" para siempre?\n\nNo se puede deshacer.",
            "Futari",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No)) != MessageBoxResult.Yes)
        {
            return;
        }

        ClearViewer();
        await _vault.DeleteAsync(row.Item.Id);
        await RefreshAsync();
    }

    private async Task DeleteForBothAsync(Contact contact, string messageId)
    {
        ActivityText.Text = "Borrando para los dos...";
        try
        {
            var settings = _settings.Load();
            if (settings.Mode == DeliveryMode.Direct)
            {
                var result = await _direct.DeleteForBothAsync(contact, messageId);
                var left = (await _vault.ListAsync()).FirstOrDefault(i => i.IsSent && i.MessageId == messageId);
                ActivityText.Text = left?.Sent switch
                {
                    null => $"Borrado para los dos ({contact.Name} lo confirmó)",
                    SentStatus.DeletePending => $"{contact.Name} no está en línea. Se borrará cuando se conecte.",
                    _ => $"No se pudo borrar. {string.Join(". ", result.Refused)}",
                };
            }
            else
            {
                await CreateRelayMessenger(settings).DeleteForBothAsync(contact, messageId);
                ActivityText.Text = $"Se borró tu copia. La de {contact.Name} se borrará cuando se conecte.";
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or RelayException or TaskCanceledException or UriFormatException)
        {
            ActivityText.Text = string.Empty;
            ShowWarning($"No se pudo pedir el borrado.\n\n{ex.Message}");
        }

        await RefreshAsync(SelectedId());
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

    private void ShowPrivacyCover()
    {
        PrivacyCover.Visibility = Visibility.Visible;
        if (_videoShown)
        {
            // La cubierta no puede tapar una ventana hija: hay que ocultarla.
            VideoArea.Visibility = Visibility.Hidden;
            if (!_videoEnded)
            {
                PauseVideo();
            }
        }
    }

    private void PrivacyCover_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        PrivacyCover.Visibility = Visibility.Collapsed;
        if (_videoShown)
        {
            VideoArea.Visibility = Visibility.Visible;
        }
    }

    private void ClearViewer()
    {
        Viewer.Source = null;
        SpoilerCover.Visibility = Visibility.Collapsed;
        if (_videoShown)
        {
            HideVideo(string.Empty);
        }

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
