/** Schedules minute-by-minute sensor sampling; all collection logic stays in the BLL. */
using Backend.BLL.Interfaces;

namespace Backend.API;

public sealed class SensorReadingBackgroundService(
    IServiceScopeFactory scopeFactory, ILogger<SensorReadingBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        // Delay the first collection so startup/migrations are not blocked by sampling.
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IDeviceService>()
                    .CollectSensorReadingsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogError(exception, "Sensor measurement collection failed."); }
        }
    }
}
