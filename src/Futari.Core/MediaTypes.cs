namespace Futari.Core;

public static class MediaTypes
{
    public const string OpenFileFilter =
        "Fotos y videos|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.webp;*.heic;*.mp4;*.mov|Todos los archivos|*.*";

    /// <summary>Deduce el tipo ("photo" o "video") y el MIME a partir de la extensión.</summary>
    public static bool TryDetect(string path, out string kind, out string mimeType)
    {
        (kind, mimeType) = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => ("photo", "image/jpeg"),
            ".png" => ("photo", "image/png"),
            ".gif" => ("photo", "image/gif"),
            ".bmp" => ("photo", "image/bmp"),
            ".webp" => ("photo", "image/webp"),
            ".heic" => ("photo", "image/heic"),
            ".mp4" => ("video", "video/mp4"),
            ".mov" => ("video", "video/quicktime"),
            _ => (string.Empty, string.Empty),
        };
        return kind.Length > 0;
    }

    /// <summary>Lo mismo a partir del tipo MIME, que es lo que entrega el selector de archivos de Android.</summary>
    public static bool TryFromMime(string? mime, out string kind)
    {
        kind = mime?.ToLowerInvariant() switch
        {
            "image/jpeg" or "image/png" or "image/gif" or "image/bmp" or "image/webp" or "image/heic" or "image/heif" => "photo",
            { } m when m.StartsWith("video/", StringComparison.Ordinal) => "video",
            _ => string.Empty,
        };
        return kind.Length > 0;
    }
}
