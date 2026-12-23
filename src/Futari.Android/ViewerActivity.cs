using System.Security.Cryptography;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Media;
using Android.Views;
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

    protected override async void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.viewer);
        if (!OpenVault() || !Guid.TryParse(Intent?.GetStringExtra(ItemId), out var id))
        {
            return;
        }

        Find<Button>(Resource.Id.delete).Click += (_, _) => Delete(id);

        try
        {
            var item = (await Task.Run(() => Host.Vault.ListAsync())).FirstOrDefault(i => i.Id == id);
            if (item is null)
            {
                Finish();
                return;
            }

            var date = item.SentAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            Find<TextView>(Resource.Id.details).Text = $"{Host.NameOf(item)}, {date}\n{item.Caption}".Trim();

            var bytes = await Task.Run(() => Host.Vault.OpenAsync(id));
            if (item.Kind == MediaKind.Video)
            {
                ShowVideo(bytes);
            }
            else
            {
                await ShowPhotoAsync(bytes);
            }
        }
        catch (Exception ex) when (ex is IOException or KeyNotFoundException or InvalidDataException or CryptographicException or Java.Lang.Exception)
        {
            ShowMessage($"No se pudo mostrar este archivo.\n{ex.Message}");
        }
    }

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

    private void Delete(Guid id)
        => Confirm("¿Eliminar para siempre? No se puede deshacer.", "Eliminar", async () =>
        {
            await Task.Run(() => Host.Vault.DeleteAsync(id));
            Finish();
        });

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
