namespace Futari.Core.Direct;

/// <summary>
/// Cola de salida: sobres ya cifrados para su destinatario que esperan a que la otra PC esté en línea.
/// Se guardan como {root}/{id del contacto}/{id}.bin. Solo el destinatario puede abrirlos.
/// </summary>
public sealed class Outbox(string root)
{
    private const string MessageTag = "msg";
    private const string DeleteTag = "del";

    public void Enqueue(Guid contactId, byte[] envelope, string messageId) => Write(contactId, envelope, MessageTag, messageId);

    /// <summary>Encola el pedido de borrar <paramref name="messageId"/> y quita el envío si todavía no había salido.</summary>
    public void EnqueueDelete(Guid contactId, byte[] envelope, string messageId)
    {
        var suffixes = new[] { Suffix(MessageTag, messageId), Suffix(DeleteTag, messageId) };
        var previous = Pending(contactId).Where(p => suffixes.Any(s => p.EndsWith(s, StringComparison.Ordinal))).ToList();
        Write(contactId, envelope, DeleteTag, messageId);
        previous.ForEach(File.Delete);
    }

    /// <summary>A qué envío corresponde un archivo de la cola y si es un pedido de borrado.</summary>
    public static (string? MessageId, bool IsDelete) Describe(string path)
    {
        // {fecha}-{msg|del}-{identificador en hexadecimal}. Las versiones anteriores no ponían el identificador.
        var parts = Path.GetFileNameWithoutExtension(path).Split('-');
        return parts is [_, MessageTag or DeleteTag, { Length: 64 } hex]
            ? (Convert.ToBase64String(Convert.FromHexString(hex)), parts[1] == DeleteTag)
            : (null, false);
    }

    private void Write(Guid contactId, byte[] envelope, string tag, string messageId)
    {
        var dir = Path.Combine(root, contactId.ToString("N"));
        Directory.CreateDirectory(dir);
        // Prefijo de tiempo para entregar en el mismo orden en que se envió.
        AtomicFile.WriteAllBytes(Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}{Suffix(tag, messageId)}"), envelope);
    }

    private static string Suffix(string tag, string messageId)
        => $"-{tag}-{Convert.ToHexString(Convert.FromBase64String(messageId))}.bin";

    public IReadOnlyList<string> Pending(Guid contactId)
    {
        var dir = Path.Combine(root, contactId.ToString("N"));
        return Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.bin").Order(StringComparer.Ordinal).ToList()
            : [];
    }

    public int CountAll()
        => Directory.Exists(root) ? Directory.GetFiles(root, "*.bin", SearchOption.AllDirectories).Length : 0;

    public void Remove(string path) => File.Delete(path);

    /// <summary>Descarta lo pendiente para un contacto (por ejemplo, si se quitó de la lista).</summary>
    public void Clear(Guid contactId)
    {
        var dir = Path.Combine(root, contactId.ToString("N"));
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
