namespace Futari.Core.Crypto;

/// <summary>
/// Protege el secreto maestro de la bóveda con algo atado a esta PC (TPM o DPAPI).
/// </summary>
public interface IKeyProtector
{
    /// <summary>Nombre que se guarda en device.json para saber con qué se protegió.</summary>
    string Name { get; }

    /// <summary>True si la clave vive en hardware (TPM) y no se puede exportar.</summary>
    bool IsHardwareBacked { get; }

    byte[] Protect(ReadOnlySpan<byte> secret);

    byte[] Unprotect(ReadOnlySpan<byte> protectedSecret);
}
