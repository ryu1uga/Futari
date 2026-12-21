namespace Futari.Core.Vault;

public enum MediaKind
{
    Photo,
    Video,
}

public sealed record VaultItem(
    Guid Id,
    MediaKind Kind,
    string MimeType,
    DateTimeOffset SentAt,
    DateTimeOffset ReceivedAt,
    long SizeBytes,
    string? Caption,
    string SenderKey);

/// <summary>El sobre es válido, pero quien lo envió no está en tus contactos.</summary>
public sealed class UnknownSenderException(string senderFingerprint)
    : Exception($"El remitente {senderFingerprint} no está en tus contactos.")
{
    public string SenderFingerprint { get; } = senderFingerprint;
}
