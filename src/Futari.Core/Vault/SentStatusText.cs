namespace Futari.Core.Vault;

public static class SentStatusText
{
    /// <summary>Estado de un envío en pocas palabras.</summary>
    /// <param name="hasContact">False si ya quitaste a esa persona: lo que estaba en cola se descartó.</param>
    public static string Describe(this SentStatus status, bool hasContact) => status switch
    {
        SentStatus.Pending => hasContact ? "en cola" : "no se envió",
        SentStatus.Delivered => "entregado",
        SentStatus.Uploaded => "enviado al relay",
        SentStatus.Refused => "rechazado",
        SentStatus.DeletePending => hasContact ? "se borrará cuando se conecte" : "no se borró en su dispositivo",
        SentStatus.DeleteRefused => "no se pudo borrar en su dispositivo",
        _ => string.Empty,
    };
}
