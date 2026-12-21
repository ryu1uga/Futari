using System.Runtime.Versioning;
using Futari.Core.Crypto;

namespace Futari.Desktop.Security;

[SupportedOSPlatform("windows")]
public static class KeyProtectorFactory
{
    /// <summary>
    /// Si la bóveda ya existe, usa el mismo protector con el que se creó.
    /// Si es nueva, prefiere el TPM y cae a DPAPI solo si no hay TPM.
    /// </summary>
    public static IKeyProtector Resolve(string deviceFilePath)
        => DeviceKeyStore.ReadProtectorName(deviceFilePath) switch
        {
            null => TpmKeyProtector.IsAvailable() ? new TpmKeyProtector() : new DpapiKeyProtector(),
            TpmKeyProtector.ProtectorName => new TpmKeyProtector(),
            DpapiKeyProtector.ProtectorName => new DpapiKeyProtector(),
            var other => throw new InvalidOperationException($"Protector desconocido en device.json: {other}."),
        };
}
