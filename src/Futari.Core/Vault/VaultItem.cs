namespace Futari.Core.Vault;

public enum MediaKind
{
    Photo,
    Video,
}

/// <summary>En qué quedó algo que enviaste.</summary>
public enum SentStatus
{
    /// <summary>En la cola: el otro dispositivo todavía no lo recibió.</summary>
    Pending,

    /// <summary>El otro dispositivo confirmó que lo guardó.</summary>
    Delivered,

    /// <summary>Está en el relay; el relay no avisa cuándo se descarga.</summary>
    Uploaded,

    /// <summary>El otro dispositivo no lo aceptó.</summary>
    Refused,

    /// <summary>Pediste borrarlo para los dos y falta que el otro dispositivo confirme.</summary>
    DeletePending,

    /// <summary>El otro dispositivo no aceptó borrarlo (por ejemplo, tiene una versión anterior de Futari).</summary>
    DeleteRefused,
}

/// <param name="PeerKey">Clave pública de la otra persona: quien lo envió o, si es tuyo, para quién es.</param>
/// <param name="MessageId">Identifica el envío en los dos dispositivos. Null en lo recibido con versiones antiguas.</param>
/// <param name="Sent">Null si lo recibiste; si lo enviaste, en qué quedó.</param>
/// <param name="Spoiler">Quien lo envió pidió que se muestre tapado.</param>
public sealed record VaultItem(
    Guid Id,
    MediaKind Kind,
    string MimeType,
    DateTimeOffset SentAt,
    DateTimeOffset ReceivedAt,
    long SizeBytes,
    string? Caption,
    string PeerKey,
    string? MessageId = null,
    SentStatus? Sent = null,
    bool Spoiler = false)
{
    public bool IsSent => Sent is not null;
}

/// <summary>Qué hizo la bóveda con un sobre recibido.</summary>
/// <param name="Item">Lo guardado, o null si no había nada que guardar.</param>
/// <param name="IsNew">False si ya se había recibido antes.</param>
/// <param name="DeletedBySender">El remitente borró algo que te había enviado.</param>
public sealed record ImportOutcome(VaultItem? Item, bool IsNew, bool DeletedBySender, string SenderKey);

/// <summary>El sobre es válido, pero quien lo envió no está en tus contactos.</summary>
public sealed class UnknownSenderException(string senderFingerprint)
    : Exception($"El remitente {senderFingerprint} no está en tus contactos.")
{
    public string SenderFingerprint { get; } = senderFingerprint;
}
