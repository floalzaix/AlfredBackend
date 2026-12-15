/** Evaluate alerts independently of dashboard traffic, once per minute. */
using Backend.BLL.Interfaces;

namespace Backend.API;

public sealed class NotificationBackgroundService(IServiceScopeFactory scopes,
    ILogger<NotificationBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<INotificationService>().EvaluateAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Notification evaluation failed."); }
        }
    }
}
