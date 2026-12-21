namespace Futari.Core;

/// <summary>
/// Rutas de datos locales. Nada de esto vive dentro del repo.
/// La variable de entorno FUTARI_DATA_DIR permite usar otra carpeta (por ejemplo, para probar dos identidades en la misma PC).
/// </summary>
public static class FutariPaths
{
    public static string Root { get; } =
        Environment.GetEnvironmentVariable("FUTARI_DATA_DIR") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Futari");

    public static string DeviceFile => Path.Combine(Root, "device.json");

    public static string Vault => Path.Combine(Root, "vault");

    public static string ContactsFile => Path.Combine(Root, "contacts.bin");

    public static string SettingsFile => Path.Combine(Root, "settings.bin");

    public static string Outbox => Path.Combine(Root, "outbox");
}
