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
        if (Interlocked.Increment(ref _visible) == 1)
        {
            AppLock.OnReturned();
        }

        ShowContent(!AppLock.IsLocked(this));
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (!AppLock.IsLocked(this))
        {
            ShowContent(true);
        }
        else if (AppLock.CreatePrompt(this) is { } prompt)
        {
            StartActivityForResult(prompt, AppLock.RequestCode);
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != AppLock.RequestCode)
        {
            return;
        }

        if (resultCode == Result.Ok)
        {
            AppLock.Unlock();
            ShowContent(true);
        }
        else
        {
            FinishAffinity(); // Canceló: se cierran todas las pantallas. El servicio sigue recibiendo.
        }
    }

    private void ShowContent(bool visible)
        => FindViewById<View>(Android.Resource.Id.Content)!.Visibility = visible ? ViewStates.Visible : ViewStates.Invisible;

    protected override void OnStop()
    {
        if (Interlocked.Decrement(ref _visible) == 0)
        {
            AppLock.OnLeft();
        }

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
