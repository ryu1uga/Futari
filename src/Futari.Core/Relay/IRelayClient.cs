namespace Futari.Core.Relay;

/// <summary>Descarga los blobs cifrados pendientes del relay y confirma su recepción para que se borren allá.</summary>
public interface IRelayClient
{
    Task<IReadOnlyList<PendingBlob>> GetPendingAsync(CancellationToken ct = default);

    Task<Stream> DownloadAsync(Guid blobId, CancellationToken ct = default);

    Task AcknowledgeAsync(Guid blobId, CancellationToken ct = default);
}

public sealed record PendingBlob(Guid Id, long SizeBytes, DateTimeOffset UploadedAt);
