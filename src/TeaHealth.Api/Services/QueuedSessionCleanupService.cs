using Microsoft.Extensions.Options;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class QueuedSessionCleanupService(
    IServiceProvider serviceProvider,
    IOptions<SessionPresenceOptions> sessionPresenceOptions,
    ILogger<QueuedSessionCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                var teaService = scope.ServiceProvider.GetRequiredService<TeaService>();
                await teaService.CleanupStaleQueuedSessionsAsync();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Queued session cleanup tick failed.");
            }

            var intervalSeconds = Math.Max(3, sessionPresenceOptions.Value.CleanupIntervalSeconds);
            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), stoppingToken);
        }
    }
}
