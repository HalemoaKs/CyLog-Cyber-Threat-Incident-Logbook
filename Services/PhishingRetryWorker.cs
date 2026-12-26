using Microsoft.EntityFrameworkCore;

namespace CyLog.Services;

public sealed class PhishingRetryWorker(IServiceScopeFactory scopes, ILogger<PhishingRetryWorker> logger)
    : BackgroundService
{
    private int _cursor;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Cannot load pending phishing checks ({ErrorType})", ex.GetType().Name);
            }
        }
    }

    public async Task RunBatchAsync(CancellationToken token)
    {
        using var batch = scopes.CreateScope();
        var ids = await batch.ServiceProvider.GetRequiredService<IncidentService>()
            .PendingCheckIdsAsync(_cursor, token);
        foreach (var id in ids)
        {
            token.ThrowIfCancellationRequested();
            _cursor = id;
            // A failed save must never leave tracked writes for the next incident.
            using var scope = scopes.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IncidentService>().RetryCheckAsync(id, token);
            }
            catch (DbUpdateConcurrencyException)
            {
                logger.LogDebug("Incident {IncidentId} changed during phishing retry", id);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                logger.LogWarning("Phishing retry failed for incident {IncidentId} ({ErrorType})", id, ex.GetType().Name);
            }
        }
    }
}
