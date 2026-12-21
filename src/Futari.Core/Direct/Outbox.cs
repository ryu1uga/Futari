namespace Futari.Core.Direct;

/// <summary>
/// Cola de salida: sobres ya cifrados para su destinatario que esperan a que la otra PC esté en línea.
/// Se guardan como {root}/{id del contacto}/{id}.bin. Solo el destinatario puede abrirlos.
/// </summary>
public sealed class Outbox(string root)
{
    public void Enqueue(Guid contactId, byte[] envelope)
    {
        var dir = Path.Combine(root, contactId.ToString("N"));
        Directory.CreateDirectory(dir);
        // Prefijo de tiempo para entregar en el mismo orden en que se envió.
        var name = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.bin";
        AtomicFile.WriteAllBytes(Path.Combine(dir, name), envelope);
    }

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
