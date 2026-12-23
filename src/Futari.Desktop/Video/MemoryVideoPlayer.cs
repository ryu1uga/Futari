using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using LibVLCSharp.Shared;

namespace Futari.Desktop.Video;

/// <summary>
/// Reproduce un video ya descifrado directamente desde la memoria, sin escribirlo en disco.
/// Los eventos llegan desde hilos de VLC.
/// </summary>
public sealed class MemoryVideoPlayer
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private LibVLC? _vlc;
    private Session? _session;
    private int _volume = 100;

    /// <summary>Posición y duración en milisegundos.</summary>
    public event Action<long, long>? Progress;

    public event Action? Ended;

    public event Action? Failed;

    public bool IsPlaying => _session?.Player.IsPlaying ?? false;

    /// <summary>De 0 a 100. Se mantiene de un video a otro mientras la app esté abierta.</summary>
    public int Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 100);
            if (_session is { } session)
            {
                session.Player.Volume = _volume;
            }
        }
    }

    /// <summary>
    /// Detiene lo anterior y reproduce <paramref name="video"/>, que pasa a ser de esta clase: lo borra al terminar.
    /// </summary>
    /// <param name="surface">Ventana donde dibujar. Sin ella VLC abriría una propia, que no está protegida contra capturas.</param>
    /// <param name="stillWanted">Se consulta justo antes de empezar, por si se eligió otra cosa mientras tanto.</param>
    public async Task PlayAsync(byte[] video, nint surface, Func<bool> stillWanted)
    {
        await _lock.WaitAsync();
        try
        {
            if (surface == 0)
            {
                throw new InvalidOperationException("La superficie de video no está lista.");
            }

            // Detener y crear en otro hilo: VLC puede necesitar que la ventana siga respondiendo.
            await Task.Run(StopCore);
            if (!stillWanted())
            {
                CryptographicOperations.ZeroMemory(video);
                return;
            }

            _session = await Task.Run(() => CreateSession(video, surface));
        }
        catch
        {
            CryptographicOperations.ZeroMemory(video);
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await Task.Run(StopCore);
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Pause() => _session?.Player.SetPause(true);

    public void Resume() => _session?.Player.SetPause(false);

    public void Seek(long milliseconds)
    {
        if (_session is { } session)
        {
            session.Player.Time = milliseconds;
        }
    }

    private Session CreateSession(byte[] video, nint surface)
    {
        if (_vlc is null)
        {
            var arch = RuntimeInformation.ProcessArchitecture == Architecture.X86 ? "win-x86" : "win-x64";
            LibVLCSharp.Shared.Core.Initialize(Path.Combine(AppContext.BaseDirectory, "libvlc", arch));
            _vlc = new LibVLC("--no-video-title-show", "--no-snapshot-preview", "--no-stats");
        }

        var stream = new MemoryStream(video, writable: false);
        var input = new StreamMediaInput(stream);
        var media = new Media(_vlc, input);
        var player = new MediaPlayer(media)
        {
            Hwnd = surface,
            // Sin atajos de VLC: uno de ellos guarda una captura del video.
            EnableKeyInput = false,
            EnableMouseInput = false,
            Volume = _volume,
        };
        var session = new Session(video, stream, input, media, player);

        long length = 0;
        player.LengthChanged += (_, e) => length = e.Length;
        player.TimeChanged += (_, e) => Progress?.Invoke(e.Time, length);
        player.Playing += (_, _) => Task.Run(() => ApplyVolumeAsync(player)); // Desde un evento no se puede llamar a VLC.
        player.EndReached += (_, _) => Ended?.Invoke();
        player.EncounteredError += (_, _) => Failed?.Invoke();

        if (!player.Play())
        {
            session.Close();
            throw new InvalidOperationException("VLC no pudo iniciar la reproducción.");
        }

        return session;
    }

    /// <summary>VLC puede ignorar el volumen puesto antes de abrir el audio, así que se repite al empezar.</summary>
    private async Task ApplyVolumeAsync(MediaPlayer player)
    {
        await _lock.WaitAsync();
        try
        {
            if (ReferenceEquals(_session?.Player, player))
            {
                player.Volume = _volume;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private void StopCore()
    {
        var session = _session;
        _session = null;
        session?.Close();
    }

    private sealed record Session(byte[] Video, MemoryStream Stream, StreamMediaInput Input, Media Media, MediaPlayer Player)
    {
        public void Close()
        {
            Player.Stop();
            Player.Dispose();
            Media.Dispose();
            Input.Dispose();
            Stream.Dispose();
            CryptographicOperations.ZeroMemory(Video);
        }
    }
}
