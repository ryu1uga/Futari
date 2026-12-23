using Android.Content;
using Android.OS;

namespace Futari.Droid;

/// <summary>
/// Pide la huella, el rostro o el PIN del celular para ver la app. Es una barrera de pantalla: la bóveda se sigue
/// pudiendo abrir por dentro, porque Futari tiene que guardar lo que llega con el celular bloqueado.
/// </summary>
internal static class AppLock
{
    public const int RequestCode = 9001;

    /// <summary>Margen para ir al selector de archivos o a Compartir sin tener que desbloquear de nuevo.</summary>
    private const long GraceMilliseconds = 30_000;

    private const string PreferencesName = "futari";
    private const string EnabledKey = "app-lock";

    private static bool _unlocked;
    private static long _leftAt;

    public static bool IsEnabled(Context context)
        => context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!.GetBoolean(EnabledKey, true);

    public static void SetEnabled(Context context, bool value)
        => context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!.Edit()!.PutBoolean(EnabledKey, value)!.Apply();

    /// <summary>Sin PIN, patrón o contraseña en el celular no hay nada que pedir.</summary>
    public static bool IsAvailable(Context context) => Keyguard(context).IsDeviceSecure;

    public static bool IsLocked(Context context) => !_unlocked && IsEnabled(context) && IsAvailable(context);

    public static void Unlock() => _unlocked = true;

    /// <summary>La última pantalla de Futari dejó de verse.</summary>
    public static void OnLeft() => _leftAt = SystemClock.ElapsedRealtime();

    /// <summary>Vuelve a verse una pantalla de Futari.</summary>
    public static void OnReturned()
    {
        if (SystemClock.ElapsedRealtime() - _leftAt > GraceMilliseconds)
        {
            _unlocked = false;
        }
    }

    public static Intent? CreatePrompt(Context context)
    {
#pragma warning disable CA1422 // Obsoleto desde Android 10, pero es la única forma igual en todas las versiones y acepta huella y PIN.
        return Keyguard(context).CreateConfirmDeviceCredentialIntent("Futari", "Confirma que eres tú");
#pragma warning restore CA1422
    }

    private static KeyguardManager Keyguard(Context context)
        => (KeyguardManager)context.GetSystemService(Context.KeyguardService)!;
}
