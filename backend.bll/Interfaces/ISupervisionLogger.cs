/**
 * Writes supervision events (SUP-04).
 *
 * Never throws: a failing log must not break the action it describes
 * (login, device command…). Failures go to the application logger.
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.BLL.Interfaces;

//
//  Interface
//

public interface ISupervisionLogger
{
    Task LogAsync(
        SupervisionLogType type,
        SupervisionLogLevel level,
        string message,
        Guid? userId = null,
        Guid? householdId = null,
        CancellationToken cancellationToken = default);
}
