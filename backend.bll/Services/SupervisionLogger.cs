/**
 * Database-backed supervision logger (SUP-04). See ISupervisionLogger.
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.Extensions.Logging;

namespace Backend.BLL.Services;

//
//  Class
//

public class SupervisionLogger(
    ISupervisionRepository supervisionRepository,
    TimeProvider timeProvider,
    ILogger<SupervisionLogger> logger
) : ISupervisionLogger
{
    private const int MaxMessageLength = 1000;

    public async Task LogAsync(
        SupervisionLogType type,
        SupervisionLogLevel level,
        string message,
        Guid? userId = null,
        Guid? householdId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await supervisionRepository.AddLogAsync(new SupervisionLog
            {
                Id = Guid.NewGuid(),
                OccurredAt = timeProvider.GetUtcNow().UtcDateTime,
                Type = type,
                Level = level,
                Message = message.Length > MaxMessageLength ? message[..MaxMessageLength] : message,
                UserId = userId,
                HouseholdId = householdId
            }, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not write supervision log: {Message}", message);
        }
    }
}
