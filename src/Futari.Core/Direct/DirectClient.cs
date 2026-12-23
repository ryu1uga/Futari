using System.Net.Sockets;
using Futari.Core.Contacts;

namespace Futari.Core.Direct;

public interface IDirectClient
{
    /// <summary>Entrega un sobre a otra PC. Devuelve null si no se pudo conectar (se reintentará).</summary>
    Task<DeliveryStatus?> DeliverAsync(PeerAddress address, byte[] envelope, CancellationToken ct = default);
}

public sealed class DirectClient : IDirectClient
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan TransferTimeout = TimeSpan.FromMinutes(15);

    private const int ChunkSize = 256 * 1024;

    public async Task<DeliveryStatus?> DeliverAsync(PeerAddress address, byte[] envelope, CancellationToken ct = default)
    {
        using var client = new TcpClient();
        try
        {
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                connect.CancelAfter(ConnectTimeout);
                await client.ConnectAsync(address.Host.Trim('[', ']'), address.Port, connect.Token);
            }

            using var transfer = CancellationTokenSource.CreateLinkedTokenSource(ct);
            transfer.CancelAfter(TransferTimeout);

            var stream = client.GetStream();
            var response = ReadStatusAsync(stream, transfer.Token);
            try
            {
                await stream.WriteAsync(DirectProtocol.BuildHeader(envelope.LongLength), transfer.Token);
                for (var offset = 0; offset < envelope.Length && !response.IsCompleted; offset += ChunkSize)
                {
                    await stream.WriteAsync(envelope.AsMemory(offset, Math.Min(ChunkSize, envelope.Length - offset)), transfer.Token);
                }

                await stream.FlushAsync(transfer.Token);
            }
            catch (IOException)
            {
                // El otro lado dejó de leer: si alcanzó a responder (por ejemplo, "demasiado grande"), esa respuesta vale.
            }

            return await response;
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or EndOfStreamException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>Se lee en paralelo al envío para poder parar antes si el otro lado rechaza el sobre.</summary>
    private static async Task<DeliveryStatus?> ReadStatusAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[1];
        try
        {
            await stream.ReadExactlyAsync(buffer, ct);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            return null; // Se cortó sin responder: se reintentará.
        }

        return Enum.IsDefined(typeof(DeliveryStatus), buffer[0]) ? (DeliveryStatus)buffer[0] : DeliveryStatus.ServerError;
    }
}
