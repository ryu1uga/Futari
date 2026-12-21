using Microsoft.Extensions.Options;

namespace Futari.Relay;

/// <summary>Cada hora borra los sobres que llevan más de BlobTtlHours sin descargarse.</summary>
public sealed class ExpiredBlobCleaner(BlobStore store, IOptions<RelayOptions> options, ILogger<ExpiredBlobCleaner> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            var cutoff = DateTimeOffset.UtcNow.AddHours(-options.Value.BlobTtlHours);
            var deleted = store.DeleteOlderThan(cutoff);
            if (deleted > 0)
            {
                logger.LogInformation("Se borraron {Count} sobres vencidos.", deleted);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
