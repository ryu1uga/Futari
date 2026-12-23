using System.Security.Cryptography;
using Android.Content;
using Android.Views;

namespace Futari.Droid;

/// <summary>
/// Base de todas las pantallas: bloquea capturas, grabaciones y la miniatura en "apps recientes", y abre la bóveda.
/// </summary>
public abstract class SecureActivity : Activity
{
    private static int _visible;

    public static bool IsAnyVisible => Volatile.Read(ref _visible) > 0;

    /// <summary>Solo es válido si <see cref="OpenVault"/> devolvió true.</summary>
    protected FutariHost Host { get; private set; } = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Window!.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
        base.OnCreate(savedInstanceState);
    }

    protected override void OnStart()
    {
        base.OnStart();
        Interlocked.Increment(ref _visible);
    }

    protected override void OnStop()
    {
        Interlocked.Decrement(ref _visible);
        base.OnStop();
    }

    protected bool OpenVault()
    {
        try
        {
            Host = FutariHost.Get(this);
            return true;
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or InvalidDataException or InvalidOperationException)
        {
            new AlertDialog.Builder(this)
                .SetTitle("No se pudo abrir la bóveda")!
                .SetMessage(ex.Message)!
                .SetCancelable(false)!
                .SetPositiveButton("Cerrar", (_, _) => Finish())!
                .Show();
            return false;
        }
    }

    protected T Find<T>(int id)
        where T : View
        => FindViewById<T>(id)!;

    protected void Tell(string message)
        => new AlertDialog.Builder(this).SetMessage(message)!.SetPositiveButton("Entendido", (_, _) => { })!.Show();

    protected void Confirm(string message, string action, Action onYes)
        => new AlertDialog.Builder(this)
            .SetMessage(message)!
            .SetPositiveButton(action, (_, _) => onYes())!
            .SetNegativeButton("Cancelar", (_, _) => { })!
            .Show();
}
