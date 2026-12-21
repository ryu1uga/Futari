namespace Futari.Core.Vault;

public enum MediaKind
{
    Photo,
    Video,
}

public sealed record ItemMetadata(MediaKind Kind, DateTimeOffset SentAt, string? Caption = null);

public sealed record VaultItem(Guid Id, ItemMetadata Metadata, DateTimeOffset ReceivedAt, long SizeBytes);
