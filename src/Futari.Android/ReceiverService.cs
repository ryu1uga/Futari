using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;

namespace Futari.Droid;

/// <summary>
/// Mantiene vivo el proceso para recibir y reintentar con la app cerrada. Se declara en AndroidManifest.xml.
/// </summary>
[Register("com.ryu1uga.futari.ReceiverService")]
public sealed class ReceiverService : Service
{
    /// <summary>Arranca o detiene el servicio según el ajuste.</summary>
    public static void Update(Context context)
    {
        var intent = new Intent(context, typeof(ReceiverService));
        if (!FutariHost.ReceivesInBackground(context))
        {
            context.StopService(intent);
            return;
        }

        try
        {
            context.StartForegroundService(intent);
        }
        catch (Java.Lang.IllegalStateException)
        {
            // Android no dejó arrancarlo desde segundo plano: arrancará al abrir la app.
        }
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var notification = Notifications.ForService(this);
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            StartForeground(Notifications.ServiceId, notification, ForegroundService.TypeSpecialUse);
        }
        else
        {
            StartForeground(Notifications.ServiceId, notification);
        }

        try
        {
            FutariHost.Get(this).Start();
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            StopSelf(); // La pantalla principal explica el problema al abrir la app.
            return StartCommandResult.NotSticky;
        }

        return StartCommandResult.Sticky;
    }
}

/// <summary>Vuelve a quedar listo para recibir después de reiniciar el celular o actualizar la app.</summary>
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null && intent?.Action is Intent.ActionBootCompleted or Intent.ActionMyPackageReplaced)
        {
            ReceiverService.Update(context);
        }
    }
}
