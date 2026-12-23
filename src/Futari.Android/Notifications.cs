using Android.Content;

namespace Futari.Droid;

/// <summary>Las notificaciones nunca dicen quién envió ni qué llegó: se ven con el celular bloqueado.</summary>
internal static class Notifications
{
    public const int ServiceId = 1;
    private const int ReceivedId = 2;
    private const string ServiceChannel = "service";
    private const string ReceivedChannel = "received";

    public static Notification ForService(Context context)
    {
        EnsureChannels(context);
        return new Notification.Builder(context, ServiceChannel)
            .SetSmallIcon(Resource.Drawable.ic_notification)!
            .SetContentTitle("Futari")!
            .SetContentText("Listo para recibir")!
            .SetContentIntent(OpenApp(context))!
            .SetOngoing(true)!
            .Build()!;
    }

    public static void ShowReceived(Context context)
    {
        EnsureChannels(context);
        var notification = new Notification.Builder(context, ReceivedChannel)
            .SetSmallIcon(Resource.Drawable.ic_notification)!
            .SetContentTitle("Futari")!
            .SetContentText("Tienes algo nuevo")!
            .SetContentIntent(OpenApp(context))!
            .SetAutoCancel(true)!
            .Build()!;
        Manager(context).Notify(ReceivedId, notification); // Sin permiso de notificaciones, Android lo ignora.
    }

    public static void ClearReceived(Context context) => Manager(context).Cancel(ReceivedId);

    private static void EnsureChannels(Context context)
    {
        Manager(context).CreateNotificationChannel(new NotificationChannel(ServiceChannel, "Recepción en segundo plano", NotificationImportance.Low));
        Manager(context).CreateNotificationChannel(new NotificationChannel(ReceivedChannel, "Archivos recibidos", NotificationImportance.Default));
    }

    private static PendingIntent OpenApp(Context context)
        => PendingIntent.GetActivity(
            context,
            0,
            new Intent(context, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    private static NotificationManager Manager(Context context)
        => (NotificationManager)context.GetSystemService(Context.NotificationService)!;
}
