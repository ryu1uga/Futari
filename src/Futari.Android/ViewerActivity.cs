using System.Net.Http;
using System.Security.Cryptography;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Media;
using Android.Views;
using Futari.Core.Contacts;
using Futari.Core.Relay;
using Futari.Core.Vault;
using Java.Nio;

namespace Futari.Droid;

/// <summary>Descifra en memoria y muestra una foto o reproduce un video. Nunca escribe el archivo en claro.</summary>
[Activity(Label = "Ver", Theme = "@style/Futari.Viewer", ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode)]
public sealed class ViewerActivity : SecureActivity, ISurfaceHolderCallback
{
    public const string ItemId = "item";

    private byte[]? _video;
    private MediaPlayer? _player;
    private ISurfaceHolder? _surface;
    private bool _prepared;
    private bool _dragging;
    private bool _closed;
    private Guid? _itemId;

    protected override async void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.viewer);
        if (!OpenVault() || !Guid.TryParse(Intent?.GetStringExtra(ItemId), out var id))
        {
            return;
        }

        Find<Button>(Resource.Id.delete).Click += async (_, _) => await AskDeleteAsync(id);
        _itemId = id;

        try
        {
            var item = (await Task.Run(() => Host.Vault.ListAsync())).FirstOrDefault(i => i.Id == id);
            if (item is null)
            {
                Finish();
                return;
            }

            var date = item.SentAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            Find<TextView>(Resource.Id.details).Text = $"{Host.Describe(item)}\n{date}  {item.Caption}".Trim();

            if (item.Spoiler)
            {
                ShowSpoiler(item);
            }
            else
            {
                await ShowItemAsync(item);
            }
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            ShowMessage($"No se pudo mostrar este archivo.\n{ex.Message}");
        }
    }

    private void ShowSpoiler(VaultItem item)
    {
        Find<TextView>(Resource.Id.message).Visibility = ViewStates.Gone;
        var cover = Find<Button>(Resource.Id.spoiler_cover);
        cover.Text = item.Kind == MediaKind.Video ? "SPOILER\nPresiona para ver el video" : "SPOILER\nPresiona para ver la foto";
        cover.Visibility = ViewStates.Visible;
        cover.Click += async (_, _) =>
        {
            cover.Visibility = ViewStates.Gone;
            ShowMessage("Descifrando");
            try
            {
                await ShowItemAsync(item);
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                ShowMessage($"No se pudo mostrar este archivo.\n{ex.Message}");
            }
        };
    }

    private async Task ShowItemAsync(VaultItem item)
    {
        var bytes = await Task.Run(() => Host.Vault.OpenAsync(item.Id));
        if (item.Kind == MediaKind.Video)
        {
            ShowVideo(bytes);
        }
        else
        {
            await ShowPhotoAsync(bytes);
        }
    }

    private static bool IsExpected(Exception ex)
        => ex is IOException or KeyNotFoundException or InvalidDataException or CryptographicException or Java.Lang.Exception;

    // ---------- Foto ----------

    private async Task ShowPhotoAsync(byte[] bytes)
    {
        Drawable drawable;
        try
        {
            // ImageDecoder aplica la orientación de la cámara y entiende HEIC y GIF animado.
            drawable = await Task.Run(() =>
                ImageDecoder.DecodeDrawable(ImageDecoder.CreateSource(ByteBuffer.Wrap(bytes)!), new ShrinkLargePhotos()));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }

        if (_closed)
        {
            return;
        }

        var photo = Find<ImageView>(Resource.Id.photo);
        photo.SetImageDrawable(drawable);
        photo.Visibility = ViewStates.Visible;
        Find<TextView>(Resource.Id.message).Visibility = ViewStates.Gone;
        (drawable as IAnimatable)?.Start();
    }

    /// <summary>Las fotos de muchos megapíxeles no caben en la pantalla ni en la memoria gráfica.</summary>
    private sealed class ShrinkLargePhotos : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
    {
        private const int MaxSide = 4096;

        public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
        {
            var side = Math.Max(info.Size.Width, info.Size.Height);
            if (side > MaxSide)
            {
                decoder.SetTargetSampleSize((side + MaxSide - 1) / MaxSide);
            }
        }
    }

    // ---------- Video ----------

    private void ShowVideo(byte[] bytes)
    {
        if (_closed)
        {
            CryptographicOperations.ZeroMemory(bytes);
            return;
        }

        _video = bytes;
        var view = Find<SurfaceView>(Resource.Id.video);
        view.SetSecure(true); // El video va en una superficie aparte: también se bloquea.
        view.Click += (_, _) => TogglePlay();
        view.Holder!.AddCallback(this);
        view.Visibility = ViewStates.Visible;

        var seek = Find<SeekBar>(Resource.Id.seek);
        seek.StartTrackingTouch += (_, _) => _dragging = true;
        seek.StopTrackingTouch += (_, _) =>
        {
            _dragging = false;
            if (_prepared)
            {
                _player?.SeekTo(seek.Progress);
            }
        };
    }

    public void SurfaceCreated(ISurfaceHolder holder)
    {
        _surface = holder;
        if (_player is not null)
        {
            _player.SetDisplay(holder);
            return;
        }

        if (_video is null)
        {
            return;
        }

        try
        {
            _player = new MediaPlayer();
            _player.Prepared += (_, _) => OnPrepared();
            _player.Completion += (_, _) => Find<SeekBar>(Resource.Id.seek).Progress = 0;
            _player.Error += (_, e) =>
            {
                e.Handled = true;
                _prepared = false;
                ShowMessage("Este celular no puede reproducir el formato de este video.");
            };
            _player.SetDataSource(new MemoryVideo(_video));
            _player.SetDisplay(holder);
            _player.PrepareAsync();
        }
        catch (Java.Lang.Exception ex)
        {
            ShowMessage($"No se pudo reproducir el video.\n{ex.Message}");
        }
    }

    public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height)
    {
    }

    public void SurfaceDestroyed(ISurfaceHolder holder)
    {
        _surface = null;
        _player?.SetDisplay(null);
    }

    private void OnPrepared()
    {
        if (_player is null)
        {
            return;
        }

        _prepared = true;
        Find<TextView>(Resource.Id.message).Visibility = ViewStates.Gone;
        FitVideo();
        Find<FrameLayout>(Resource.Id.stage).LayoutChange += (_, _) => FitVideo();

        var seek = Find<SeekBar>(Resource.Id.seek);
        seek.Max = _player.Duration;
        seek.Visibility = ViewStates.Visible;
        _player.Start();
        UpdateSeek();
    }

    /// <summary>Ajusta la superficie a la proporción del video, también al girar el celular.</summary>
    private void FitVideo()
    {
        var stage = Find<FrameLayout>(Resource.Id.stage);
        if (_player is null || _player.VideoWidth == 0 || _player.VideoHeight == 0 || stage.Width == 0)
        {
            return;
        }

        var scale = Math.Min((double)stage.Width / _player.VideoWidth, (double)stage.Height / _player.VideoHeight);
        var width = (int)(_player.VideoWidth * scale);
        var height = (int)(_player.VideoHeight * scale);
        var view = Find<SurfaceView>(Resource.Id.video);
        var layout = view.LayoutParameters!;
        if (layout.Width != width || layout.Height != height)
        {
            layout.Width = width;
            layout.Height = height;
            view.Post(() => view.LayoutParameters = layout);
        }
    }

    private void TogglePlay()
    {
        if (!_prepared || _player is null)
        {
            return;
        }

        if (_player.IsPlaying)
        {
            _player.Pause();
        }
        else if (_surface is not null)
        {
            _player.Start();
            UpdateSeek();
        }
    }

    private void UpdateSeek()
    {
        if (!_prepared || _player is null || !_player.IsPlaying)
        {
            return;
        }

        var seek = Find<SeekBar>(Resource.Id.seek);
        if (!_dragging)
        {
            seek.Progress = _player.CurrentPosition;
        }

        seek.PostDelayed(UpdateSeek, 250);
    }

    // ---------- Cierre ----------

    protected override void OnPause()
    {
        if (_prepared && _player is { IsPlaying: true })
        {
            _player.Pause();
        }

        base.OnPause();
    }

    protected override void OnDestroy()
    {
        _closed = true;
        _prepared = false;
        _player?.Release();
        _player = null;
        if (_video is not null)
        {
            CryptographicOperations.ZeroMemory(_video);
            _video = null;
        }

        base.OnDestroy();
    }

    protected override void OnStart()
    {
        base.OnStart();
        if (_itemId is not null)
        {
            Host.Changed += CloseIfDeleted;
            CloseIfDeleted();
        }
    }

    protected override void OnStop()
    {
        if (_itemId is not null)
        {
            Host.Changed -= CloseIfDeleted;
        }

        base.OnStop();
    }

    /// <summary>Quien lo envió puede borrarlo mientras lo estás viendo.</summary>
    private void CloseIfDeleted() => Task.Run(async () =>
    {
        var items = await Host.Vault.ListAsync();
        if (items.All(i => i.Id != _itemId))
        {
            RunOnUiThread(Finish);
        }
    });

    private async Task AskDeleteAsync(Guid id)
    {
        var item = (await Task.Run(() => Host.Vault.ListAsync())).FirstOrDefault(i => i.Id == id);
        if (item is null)
        {
            Finish();
            return;
        }

        var contact = Host.Contacts.FindByPublicKey(item.PeerKey);
        if (item is not { IsSent: true, MessageId: { } messageId } || contact is null)
        {
            Confirm("¿Eliminar para siempre? No se puede deshacer.", "Eliminar", () => DeleteHere(id));
            return;
        }

        new AlertDialog.Builder(this)
            .SetTitle("¿Borrar este envío?")!
            .SetMessage($"Puedes borrarlo también en el dispositivo de {contact.Name}. No se puede deshacer.")!
            .SetPositiveButton("Para los dos", (_, _) => DeleteForBoth(contact, messageId))!
            .SetNeutralButton("Solo mi copia", (_, _) => DeleteHere(id))!
            .SetNegativeButton("Cancelar", (_, _) => { })!
            .Show();
    }

    private async void DeleteHere(Guid id)
    {
        await Task.Run(() => Host.Vault.DeleteAsync(id));
        Finish();
    }

    private async void DeleteForBoth(Contact contact, string messageId)
    {
        var button = Find<Button>(Resource.Id.delete);
        button.Enabled = false;
        button.Text = "Borrando";
        try
        {
            var message = await Task.Run(() => Host.DeleteForBothAsync(contact, messageId));
            Toast.MakeText(this, message, ToastLength.Long)!.Show();
            Finish();
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or RelayException or OperationCanceledException or Java.Lang.Exception)
        {
            button.Enabled = true;
            button.Text = "Eliminar";
            if (!_closed)
            {
                Tell($"No se pudo pedir el borrado. {ex.Message}");
            }
        }
    }

    private void ShowMessage(string text)
    {
        if (_closed)
        {
            return;
        }

        var message = Find<TextView>(Resource.Id.message);
        message.Text = text;
        message.Visibility = ViewStates.Visible;
    }

    /// <summary>Le da al reproductor de Android el video descifrado directamente desde la memoria.</summary>
    private sealed class MemoryVideo(byte[] data) : MediaDataSource
    {
        public override long Size => data.Length;

        public override int ReadAt(long position, byte[]? buffer, int offset, int size)
        {
            if (buffer is null || position >= data.Length)
            {
                return -1;
            }

            var count = (int)Math.Min(size, data.Length - position);
            Array.Copy(data, position, buffer, offset, count);
            return count;
        }

        public override void Close()
        {
        }
    }
}
