/**
 * Business contract for the routines (ROU-01 to ROU-09).
 *
 * Definitions are passed as unsaved Routine objects (with their
 * conditions and actions) built by the controller from the DTOs.
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.BLL.Interfaces;

//
//  Interface
//

public interface IRoutineService
{
    // ROU-02 (members)
    Task<List<RoutineView>> GetRoutinesAsync(
        Guid userId, Guid householdId, CancellationToken cancellationToken = default);

    Task<RoutineView> GetRoutineAsync(
        Guid userId, Guid householdId, Guid routineId, CancellationToken cancellationToken = default);

    // ROU-01 / ROU-07 / ROU-09 (admin)
    Task<RoutineView> CreateRoutineAsync(
        Guid userId, Guid householdId, Routine definition, CancellationToken cancellationToken = default);

    // ROU-05 (admin)
    Task<RoutineView> UpdateRoutineAsync(
        Guid userId, Guid householdId, Guid routineId, Routine definition,
        CancellationToken cancellationToken = default);

    Task DeleteRoutineAsync(
        Guid userId, Guid householdId, Guid routineId, CancellationToken cancellationToken = default);

    // ROU-06 (admin)
    Task<RoutineView> SetEnabledAsync(
        Guid userId, Guid householdId, Guid routineId, bool isEnabled,
        CancellationToken cancellationToken = default);

    // ROU-03 (members)
    Task<RoutineRun> RunManuallyAsync(
        Guid userId, Guid householdId, Guid routineId, CancellationToken cancellationToken = default);

    // ROU-08 (members)
    Task<List<RoutineRun>> GetRunsAsync(
        Guid userId, Guid householdId, Guid routineId, CancellationToken cancellationToken = default);

    // ROU-04 (system): returns the number of routines run.
    Task<int> RunDueScheduledRoutinesAsync(CancellationToken cancellationToken = default);

    // ROU-07 (system): returns the number of routines run.
    Task<int> CheckThresholdRoutinesAsync(CancellationToken cancellationToken = default);
}
