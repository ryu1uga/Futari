namespace Futari.Core;

internal static class AtomicFile
{
    /// <summary>Escribe a un temporal y lo reemplaza de una vez, para no dejar archivos a medias si se corta la luz.</summary>
    public static void WriteAllBytes(string path, ReadOnlySpan<byte> data)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(data);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }
}
