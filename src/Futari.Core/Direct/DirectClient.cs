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
            await stream.WriteAsync(DirectProtocol.BuildHeader(envelope.LongLength), transfer.Token);
            await stream.WriteAsync(envelope, transfer.Token);
            await stream.FlushAsync(transfer.Token);

            var response = new byte[1];
            await stream.ReadExactlyAsync(response, transfer.Token);
            return Enum.IsDefined(typeof(DeliveryStatus), response[0]) ? (DeliveryStatus)response[0] : DeliveryStatus.ServerError;
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or EndOfStreamException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }
}
