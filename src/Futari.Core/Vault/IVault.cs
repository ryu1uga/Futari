namespace Futari.Core.Vault;

/// <summary>
/// Bóveda local: guarda los archivos cifrados en disco y solo los descifra en memoria.
/// </summary>
public interface IVault
{
    Task<IReadOnlyList<VaultItem>> ListAsync(CancellationToken ct = default);

    Task<VaultItem> StoreAsync(Stream encryptedPayload, ItemMetadata metadata, CancellationToken ct = default);

    /// <summary>Descifra el contenido en memoria. Nunca escribe el archivo en claro en disco.</summary>
    Task<ReadOnlyMemory<byte>> OpenAsync(Guid itemId, CancellationToken ct = default);

    /// <summary>Destruye la clave del ítem y borra su archivo (crypto-shredding).</summary>
    Task DeleteAsync(Guid itemId, CancellationToken ct = default);
}
