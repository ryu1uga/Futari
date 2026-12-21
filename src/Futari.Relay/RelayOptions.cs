namespace Futari.Relay;

public sealed class RelayOptions
{
    public const string Section = "Relay";

    /// <summary>Clave compartida que ambas apps envían en el header X-Futari-Key.</summary>
    public string AccessKey { get; set; } = string.Empty;

    public string StoragePath { get; set; } = "data/blobs";

    public int MaxBlobSizeMb { get; set; } = 500;

    /// <summary>Horas que un sobre espera en el relay antes de borrarse aunque nadie lo descargue.</summary>
    public int BlobTtlHours { get; set; } = 168;
}

public static class RelayHeaders
{
    public const string AccessKey = "X-Futari-Key";
}
