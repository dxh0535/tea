using Microsoft.Extensions.Hosting;

namespace TeaHealth.Api.Services;

public sealed class StartupWarmupService(StateStore stateStore, ILogger<StartupWarmupService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await stateStore.LoadAsync();
            logger.LogInformation("TeaHealth API startup warmup completed.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TeaHealth API startup warmup failed.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
