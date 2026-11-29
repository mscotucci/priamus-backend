using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Priamus.Trips.Operations.Application.Services;

namespace Priamus.Trips.Operations.Infrastructure.Storage;

/// <summary>
/// Runs <see cref="OrphanAttachmentSweep"/> a few minutes after the host starts and then once a day. A host
/// that is stopped when idle sweeps at each start instead, which is as good: the sweep only deletes files
/// older than the grace period.
/// </summary>
internal sealed class OrphanAttachmentSweepService : BackgroundService
{
    private static readonly TimeSpan DelayAfterStart = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<OrphanAttachmentSweepService> _logger;

    public OrphanAttachmentSweepService(IServiceScopeFactory scopes, ILogger<OrphanAttachmentSweepService> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(DelayAfterStart, stoppingToken);
            while (true)
            {
                await SweepAsync(stoppingToken);
                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }

    private async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var deleted = await scope.ServiceProvider.GetRequiredService<OrphanAttachmentSweep>().RunAsync(stoppingToken);
            if (deleted > 0)
            {
                _logger.LogInformation("Deleted {Count} attachment files that no attachment owns.", deleted);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed sweep is tried again at the next round; it never stops the host.
            _logger.LogError(exception, "The sweep of attachment files with no attachment failed.");
        }
    }
}
