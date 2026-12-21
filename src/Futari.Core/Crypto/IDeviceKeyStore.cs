namespace Futari.Core.Crypto;

/// <summary>
/// Par de claves del dispositivo. La privada vive en el TPM (o DPAPI como respaldo) y no se puede exportar.
/// </summary>
public interface IDeviceKeyStore
{
    bool IsHardwareBacked { get; }

    /// <summary>Crea el par de claves en el primer arranque si no existe.</summary>
    Task EnsureCreatedAsync(CancellationToken ct = default);

    /// <summary>Clave pública que ella registra en su app (por QR).</summary>
    byte[] ExportPublicKey();

    /// <summary>Desenvuelve la clave simétrica de un ítem usando la clave privada del dispositivo.</summary>
    byte[] UnwrapItemKey(ReadOnlySpan<byte> wrappedKey);
}
