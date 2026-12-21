using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Futari.Core.Direct;

/// <summary>
/// Protocolo de entrega directa entre dos PCs (sobre TCP, dentro de Tailscale):
///   solicitud: "FTR1" (4 bytes) | largo del sobre (uint64 big-endian) | sobre
///   respuesta: 1 byte con <see cref="DeliveryStatus"/>
/// El sobre ya va cifrado y firmado por el remitente; Tailscale agrega otra capa de cifrado.
/// </summary>
public static class DirectProtocol
{
    public static ReadOnlySpan<byte> Magic => "FTR1"u8;

    public const int HeaderSize = 12;

    public const long MaxEnvelopeBytes = 520L * 1024 * 1024;

    public static byte[] BuildHeader(long envelopeLength)
    {
        var header = new byte[HeaderSize];
        Magic.CopyTo(header);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(4), (ulong)envelopeLength);
        return header;
    }

    /// <summary>
    /// Solo se aceptan conexiones desde la red de Tailscale (100.64.0.0/10 y fd7a:115c:a1e0::/48) o desde esta misma PC.
    /// </summary>
    public static bool IsAllowedRemote(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => bytes[0] == 100 && (bytes[1] & 0xC0) == 64,
            AddressFamily.InterNetworkV6 => bytes[0] == 0xfd && bytes[1] == 0x7a && bytes[2] == 0x11
                && bytes[3] == 0x5c && bytes[4] == 0xa1 && bytes[5] == 0xe0,
            _ => false,
        };
    }
}

public enum DeliveryStatus : byte
{
    Accepted = 0,
    UnknownSender = 1,
    Rejected = 2,
    TooLarge = 3,
    ServerError = 4,
}
