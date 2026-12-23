using Android.Content;
using Android.OS;
using Android.Views;
using Futari.Core.Contacts;
using Futari.Core.Direct;
using Futari.Core.Settings;

namespace Futari.Droid;

[Activity(Label = "Ajustes")]
public sealed class SettingsActivity : SecureActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.settings);
        if (!OpenVault())
        {
            return;
        }

        var direct = Find<RadioButton>(Resource.Id.mode_direct);
        direct.CheckedChange += (_, _) => ShowPanels();

        // Al girar la pantalla, Android restaura lo que ya estaba escrito.
        if (savedInstanceState is null)
        {
            var current = Host.Settings.Load();
            Find<EditText>(Resource.Id.own_address).Text = current.OwnAddress;
            Find<EditText>(Resource.Id.port).Text = current.ListenPort.ToString();
            Find<EditText>(Resource.Id.relay_url).Text = current.RelayUrl;
            Find<EditText>(Resource.Id.relay_key).Text = current.AccessKey;
            Find<CheckBox>(Resource.Id.background).Checked = FutariHost.ReceivesInBackground(this);
            Find<CheckBox>(Resource.Id.app_lock).Checked = AppLock.IsEnabled(this);
            (current.Mode == DeliveryMode.Relay ? Find<RadioButton>(Resource.Id.mode_relay) : direct).Checked = true;
            ShowPanels();
        }

        Find<Button>(Resource.Id.detect).Click += (_, _) => Detect();
        Find<Button>(Resource.Id.battery).Click += (_, _) => AskBatteryExemption();
        Find<Button>(Resource.Id.save).Click += (_, _) => Save();
    }

    private void ShowPanels()
    {
        var direct = Find<RadioButton>(Resource.Id.mode_direct).Checked;
        Find<LinearLayout>(Resource.Id.direct_panel).Visibility = direct ? ViewStates.Visible : ViewStates.Gone;
        Find<LinearLayout>(Resource.Id.relay_panel).Visibility = direct ? ViewStates.Gone : ViewStates.Visible;
    }

    private void Detect()
    {
        if (TailscaleAddress.Detect() is { } address)
        {
            Find<EditText>(Resource.Id.own_address).Text = address;
        }
        else
        {
            Tell("No se encontró Tailscale. Abre la app de Tailscale, conéctala y vuelve a intentar.");
        }
    }

    private void AskBatteryExemption()
    {
        var power = (PowerManager)GetSystemService(PowerService)!;
        if (power.IsIgnoringBatteryOptimizations(PackageName))
        {
            Toast.MakeText(this, "Futari ya no tiene restricción de batería", ToastLength.Short)!.Show();
            return;
        }

        StartActivity(new Intent(
            "android.settings.REQUEST_IGNORE_BATTERY_OPTIMIZATIONS",
            Android.Net.Uri.Parse($"package:{PackageName}")));
    }

    private void Save()
    {
        var error = Find<TextView>(Resource.Id.error);
        var current = Host.Settings.Load();

        if (Find<RadioButton>(Resource.Id.mode_direct).Checked)
        {
            var address = TextOf(Resource.Id.own_address);
            if (address.Length > 0 && (!PeerAddress.TryParse(address, out var parsed) || parsed.Port != PeerAddress.DefaultPort))
            {
                error.Text = "Escribe solo el nombre o la IP de este celular en Tailscale, sin puerto.";
                return;
            }

            if (!int.TryParse(TextOf(Resource.Id.port), out var port) || port is < 1024 or > 65535)
            {
                error.Text = "El puerto debe ser un número entre 1024 y 65535.";
                return;
            }

            current = current with { Mode = DeliveryMode.Direct, OwnAddress = address, ListenPort = port };
        }
        else
        {
            var url = TextOf(Resource.Id.relay_url);
            var key = TextOf(Resource.Id.relay_key);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https")
            {
                error.Text = "La dirección del relay debe empezar con https://";
                return;
            }

            if (key.Length == 0)
            {
                error.Text = "Falta la clave de acceso.";
                return;
            }

            current = current with { Mode = DeliveryMode.Relay, RelayUrl = url, AccessKey = key };
        }

        Host.Settings.Save(current);
        FutariHost.SetReceivesInBackground(this, Find<CheckBox>(Resource.Id.background).Checked);
        ReceiverService.Update(this);

        var wantsLock = Find<CheckBox>(Resource.Id.app_lock).Checked;
        AppLock.SetEnabled(this, wantsLock);
        if (wantsLock && !AppLock.IsAvailable(this))
        {
            Toast.MakeText(this, "El celular no tiene PIN ni huella: Futari se abrirá sin bloqueo", ToastLength.Long)!.Show();
        }

        _ = Task.Run(Host.ApplySettingsAsync);
        Finish();
    }

    private string TextOf(int id) => (Find<EditText>(id).Text ?? string.Empty).Trim();
}
