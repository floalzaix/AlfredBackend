/**
 * Runs the automatic routines (ROU-04 schedules, ROU-07 thresholds)
 * every RoutineConfig.SchedulerIntervalSeconds. All the rules (once per
 * occurrence, crossing only) live in the BLL RoutineService.
 */

//
//  Imports
//

using Backend.BLL;
using Backend.BLL.Interfaces;

using Microsoft.Extensions.Options;

namespace Backend.API;

//
//  Class
//

public sealed class RoutineSchedulerBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<RoutineConfig> routineConfig,
    ILogger<RoutineSchedulerBackgroundService> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(routineConfig.Value.SchedulerIntervalSeconds));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using IServiceScope scope = scopeFactory.CreateScope();
                IRoutineService routines = scope.ServiceProvider.GetRequiredService<IRoutineService>();

                int scheduled = await routines.RunDueScheduledRoutinesAsync(stoppingToken);
                int thresholds = await routines.CheckThresholdRoutinesAsync(stoppingToken);

                if (scheduled + thresholds > 0)
                {
                    logger.LogInformation(
                        "Routines run: {Scheduled} scheduled, {Thresholds} on threshold",
                        scheduled,
                        thresholds);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // One failing tick must not stop the scheduler.
                logger.LogError(exception, "Routine scheduler tick failed.");
                using IServiceScope scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ISupervisionLogger>().LogAsync(
                    Backend.Models.SupervisionLogType.System,
                    Backend.Models.SupervisionLogLevel.Error,
                    $"Échec du planificateur de routines : {exception.Message}",
                    cancellationToken: CancellationToken.None);
            }
        }
    }
}
