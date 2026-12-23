using Futari.Core.Contacts;
using Futari.Core.Crypto;

namespace Futari.Core.Vault;

/// <summary>
/// Bóveda local: guarda los archivos cifrados en disco y solo los descifra en memoria.
/// </summary>
public interface IVault
{
    Task<IReadOnlyList<VaultItem>> ListAsync(CancellationToken ct = default);

    /// <summary>
    /// Abre un sobre recibido y lo guarda en la bóveda con una clave propia del ítem, o borra lo que el remitente
    /// pide borrar si lo había enviado él mismo.
    /// Solo acepta sobres de remitentes que estén en <paramref name="contacts"/>.
    /// </summary>
    /// <exception cref="UnknownSenderException">Si el remitente no es un contacto.</exception>
    Task<ImportOutcome> ImportEnvelopeAsync(byte[] envelope, ContactBook contacts, CancellationToken ct = default);

    /// <summary>Guarda una copia de algo que se va a enviar, en estado <see cref="SentStatus.Pending"/>.</summary>
    Task<VaultItem> AddSentAsync(string recipientKey, EnvelopeMetadata metadata, byte[] media, string messageId, CancellationToken ct = default);

    /// <summary>Actualiza el estado de un envío. No hace nada si ya borraste tu copia.</summary>
    Task SetSentStatusAsync(string messageId, SentStatus status, CancellationToken ct = default);

    /// <summary>Borra tu copia de un envío.</summary>
    Task RemoveSentAsync(string messageId, CancellationToken ct = default);

    /// <summary>Descifra el contenido en memoria. Nunca escribe el archivo en claro en disco.</summary>
    Task<byte[]> OpenAsync(Guid itemId, CancellationToken ct = default);

    /// <summary>Borra el archivo y la clave del ítem del índice.</summary>
    Task DeleteAsync(Guid itemId, CancellationToken ct = default);
}
