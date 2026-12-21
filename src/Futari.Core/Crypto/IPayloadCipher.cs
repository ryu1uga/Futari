namespace Futari.Core.Crypto;

/// <summary>Cifrado simétrico autenticado de cada archivo (AES-GCM).</summary>
public interface IPayloadCipher
{
    byte[] Decrypt(ReadOnlySpan<byte> itemKey, ReadOnlySpan<byte> payload);
}
