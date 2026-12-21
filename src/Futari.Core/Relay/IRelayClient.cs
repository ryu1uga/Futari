namespace Futari.Core.Relay;

/// <summary>
/// Cliente del relay. Cada PC tiene un buzón cuyo id se deriva de su clave pública;
/// el relay solo guarda sobres cifrados hasta que el dueño del buzón los descarga.
/// </summary>
public interface IRelayClient
{
    Task UploadAsync(string mailboxId, byte[] envelope, CancellationToken ct = default);

    Task<IReadOnlyList<PendingBlob>> ListAsync(string mailboxId, CancellationToken ct = default);

    Task<byte[]> DownloadAsync(string mailboxId, Guid blobId, CancellationToken ct = default);

    Task DeleteAsync(string mailboxId, Guid blobId, CancellationToken ct = default);
}

public sealed record PendingBlob(Guid Id, long SizeBytes, DateTimeOffset UploadedAt);
