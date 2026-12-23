using System.Net;
using System.Net.Sockets;

namespace Futari.Core.Direct;

public static class TailscaleAddress
{
    /// <summary>
    /// IP de este dispositivo en Tailscale, o null si no está conectado. Pregunta al sistema por qué interfaz
    /// saldría hacia 100.100.100.100 (el servicio local de Tailscale); no envía ningún paquete.
    /// </summary>
    public static string? Detect()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(IPAddress.Parse("100.100.100.100"), 53);
            return socket.LocalEndPoint is IPEndPoint local
                && !IPAddress.IsLoopback(local.Address)
                && DirectProtocol.IsAllowedRemote(local.Address)
                    ? local.Address.ToString()
                    : null;
        }
        catch (SocketException)
        {
            return null;
        }
    }
}
