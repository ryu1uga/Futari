using Futari.Core.Crypto;

namespace Futari.Core.Settings;

/// <summary>Ajustes guardados cifrados (incluyen la clave de acceso del relay).</summary>
public sealed class SettingsStore(string path, DeviceKeyStore keys)
{
    private readonly EncryptedJsonFile<FutariSettings> _file =
        new(path, keys.StorageKey("futari/settings-key/v1"), "futari/settings/v1");

    public FutariSettings Load() => _file.Read() ?? new FutariSettings();

    public void Save(FutariSettings settings) => _file.Write(settings);
}
