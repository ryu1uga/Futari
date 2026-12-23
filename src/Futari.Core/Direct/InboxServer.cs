using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Futari.Core.Direct;

/// <summary>
/// Escucha sobres que llegan directo desde otra PC. Cada sobre se pasa a <c>handler</c>,
/// que decide si se acepta (por ejemplo, si el remitente es un contacto).
/// </summary>
public sealed class InboxServer : IAsyncDisposable
{
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromMinutes(15);

    private readonly TcpListener _listener;
    private readonly long _maxEnvelopeBytes;
    private readonly Func<byte[], CancellationToken, Task<DeliveryStatus>> _handler;
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;
    private int _disposed;

    /// <param name="maxEnvelopeBytes">Tamaño máximo que acepta este dispositivo (en celulares conviene uno menor).</param>
    public InboxServer(
        int port,
        Func<byte[], CancellationToken, Task<DeliveryStatus>> handler,
        long maxEnvelopeBytes = DirectProtocol.MaxEnvelopeBytes)
    {
        _handler = handler;
        _maxEnvelopeBytes = Math.Min(maxEnvelopeBytes, DirectProtocol.MaxEnvelopeBytes);
        if (Socket.OSSupportsIPv6)
        {
            // Escucha IPv4 e IPv6 a la vez (Tailscale usa ambas).
            _listener = new TcpListener(IPAddress.IPv6Any, port);
            _listener.Server.DualMode = true;
        }
        else
        {
            _listener = new TcpListener(IPAddress.Any, port);
        }
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Se dispara si una conexión falla, para mostrarlo en la app (nunca incluye contenido).</summary>
    public event Action<string>? Problem;

    /// <exception cref="SocketException">Si el puerto ya está en uso.</exception>
    public void Start()
    {
        _listener.Start();
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException ex)
            {
                Problem?.Invoke(ex.Message);
                continue;
            }

            _ = Task.Run(() => HandleClientAsync(client, ct), ct);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken serverToken)
    {
        using var _ = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
        timeout.CancelAfter(ConnectionTimeout);
        var ct = timeout.Token;

        try
        {
            if (client.Client.RemoteEndPoint is not IPEndPoint remote || !DirectProtocol.IsAllowedRemote(remote.Address))
            {
                return; // Fuera de Tailscale: se corta sin responder.
            }

            var stream = client.GetStream();
            var header = new byte[DirectProtocol.HeaderSize];
            await stream.ReadExactlyAsync(header, ct);

            if (!header.AsSpan(0, 4).SequenceEqual(DirectProtocol.Magic))
            {
                return;
            }

            var length = BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(4));
            if (length == 0 || length > (ulong)_maxEnvelopeBytes)
            {
                await RespondAsync(stream, DeliveryStatus.TooLarge, ct);
                await DrainAsync(client, stream, ct);
                return;
            }

            var envelope = new byte[(int)length];
            await stream.ReadExactlyAsync(envelope, ct);

            DeliveryStatus status;
            try
            {
                status = await _handler(envelope, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Problem?.Invoke(ex.Message);
                status = DeliveryStatus.ServerError;
            }

            await RespondAsync(stream, status, ct);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or EndOfStreamException)
        {
            // Conexión cortada o lenta: el remitente lo reintentará.
        }
    }

    /// <summary>
    /// Descarta lo que el remitente alcance a mandar hasta que cierre. Si se cortara de golpe,
    /// el remitente perdería la respuesta y lo reintentaría para siempre.
    /// </summary>
    private static async Task DrainAsync(TcpClient client, NetworkStream stream, CancellationToken ct)
    {
        client.Client.Shutdown(SocketShutdown.Send);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        var buffer = new byte[64 * 1024];
        while (await stream.ReadAsync(buffer, limit.Token) > 0)
        {
        }
    }

    private static async Task RespondAsync(NetworkStream stream, DeliveryStatus status, CancellationToken ct)
    {
        await stream.WriteAsync(new[] { (byte)status }, ct);
        await stream.FlushAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _cts.Cancel();
        _listener.Stop();
        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _cts.Dispose();
    }
}
