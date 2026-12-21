using System.Windows;
using Futari.Core;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Direct;
using Futari.Core.Settings;
using Futari.Core.Vault;
using Futari.Desktop.Security;

namespace Futari.Desktop;

public partial class App : Application
{
    private DeviceKeyStore? _keys;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var protector = KeyProtectorFactory.Resolve(FutariPaths.DeviceFile);
            _keys = DeviceKeyStore.LoadOrCreate(FutariPaths.DeviceFile, protector);

            var window = new global::Futari.Desktop.MainWindow(
                _keys,
                new FileVault(FutariPaths.Vault, _keys),
                new ContactBook(FutariPaths.ContactsFile, _keys),
                new SettingsStore(FutariPaths.SettingsFile, _keys),
                new Outbox(FutariPaths.Outbox));
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"No se pudo abrir la bóveda de Futari.\n\n{ex.Message}",
                "Futari",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _keys?.Dispose();
        base.OnExit(e);
    }
}
