using Microsoft.Extensions.Options;

namespace Futari.Relay;

public sealed record BlobInfo(Guid Id, long SizeBytes, DateTimeOffset UploadedAt);

/// <summary>Guarda cada sobre como {StoragePath}/{buzón}/{id}.bin.</summary>
public sealed class BlobStore(IOptions<RelayOptions> options)
{
    private readonly string _root = Path.GetFullPath(options.Value.StoragePath);

    public static bool IsValidMailboxId(string? id)
        => id is { Length: 32 } && id.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    public async Task<BlobInfo> SaveAsync(string mailboxId, Stream body, CancellationToken ct)
    {
        var dir = Path.Combine(_root, mailboxId);
        Directory.CreateDirectory(dir);

        var id = Guid.NewGuid();
        var path = BlobPath(mailboxId, id);
        var temp = path + ".part";
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await body.CopyToAsync(file, ct);
            }

            File.Move(temp, path);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }

        var info = new FileInfo(path);
        return new BlobInfo(id, info.Length, info.CreationTimeUtc);
    }

    public IReadOnlyList<BlobInfo> List(string mailboxId)
    {
        var dir = Path.Combine(_root, mailboxId);
        if (!Directory.Exists(dir))
        {
            return [];
        }

        return new DirectoryInfo(dir).EnumerateFiles("*.bin")
            .Select(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "N", out var id)
                ? new BlobInfo(id, f.Length, f.CreationTimeUtc)
                : null)
            .OfType<BlobInfo>()
            .OrderBy(b => b.UploadedAt)
            .ToList();
    }

    public Stream? Open(string mailboxId, Guid id)
    {
        var path = BlobPath(mailboxId, id);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    public bool Delete(string mailboxId, Guid id)
    {
        var path = BlobPath(mailboxId, id);
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    public int DeleteOlderThan(DateTimeOffset cutoff)
    {
        if (!Directory.Exists(_root))
        {
            return 0;
        }

        var deleted = 0;
        foreach (var file in new DirectoryInfo(_root).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (file.CreationTimeUtc < cutoff.UtcDateTime)
            {
                file.Delete();
                deleted++;
            }
        }

        return deleted;
    }

    private string BlobPath(string mailboxId, Guid id) => Path.Combine(_root, mailboxId, $"{id:N}.bin");
}
