using Futari.Core.Contacts;

namespace Futari.Core.Vault;

/// <summary>
/// Bóveda local: guarda los archivos cifrados en disco y solo los descifra en memoria.
/// </summary>
public interface IVault
{
    Task<IReadOnlyList<VaultItem>> ListAsync(CancellationToken ct = default);

    /// <summary>
    /// Abre un sobre recibido y lo guarda en la bóveda con una clave propia del ítem.
    /// Solo acepta sobres de remitentes que estén en <paramref name="contacts"/>.
    /// </summary>
    /// <exception cref="UnknownSenderException">Si el remitente no es un contacto.</exception>
    Task<VaultItem> ImportEnvelopeAsync(byte[] envelope, ContactBook contacts, CancellationToken ct = default);

    /// <summary>Descifra el contenido en memoria. Nunca escribe el archivo en claro en disco.</summary>
    Task<byte[]> OpenAsync(Guid itemId, CancellationToken ct = default);

    /// <summary>Borra el archivo y la clave del ítem del índice.</summary>
    Task DeleteAsync(Guid itemId, CancellationToken ct = default);
}
