using Futari.Core.Crypto;

namespace Futari.Core;

/// <summary>
/// Sobre que pide borrar algo ya enviado: su tipo es "delete" y su contenido, el identificador del envío (32 bytes).
/// Va cifrado y autenticado como cualquier otro, así que solo lo puede pedir quien lo envió.
/// </summary>
internal static class DeleteRequest
{
    public const string Kind = "delete";

    private const int IdSize = 32;

    public static byte[] Seal(DeviceKeyStore keys, ReadOnlySpan<byte> recipientKey, string messageId)
        => Envelope.Seal(
            keys.PrivateKey,
            recipientKey,
            new EnvelopeMetadata(Kind, "application/octet-stream", DateTimeOffset.UtcNow),
            Convert.FromBase64String(messageId));

    public static string ReadMessageId(byte[] content)
        => content.Length == IdSize
            ? Convert.ToBase64String(content)
            : throw new InvalidDataException("Petición de borrado inválida.");
}
