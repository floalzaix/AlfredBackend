/**
 * Persistence contract for the routines and their runs (ROU stories).
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.DAL.Interfaces;

//
//  Interface
//

public interface IRoutineRepository
{
    // With conditions and actions, ordered by name (ROU-02).
    Task<List<Routine>> GetByHouseholdAsync(
        Guid householdId,
        CancellationToken cancellationToken = default);

    /// <summary>Tracked, with children. Another household's id gives null.</summary>
    Task<Routine?> GetAsync(
        Guid householdId,
        Guid routineId,
        CancellationToken cancellationToken = default);

    // Last run of each routine of the household (ROU-02).
    Task<Dictionary<Guid, RoutineRun>> GetLastRunsAsync(
        Guid householdId,
        CancellationToken cancellationToken = default);

    // ROU-08: most recent first.
    Task<List<RoutineRun>> GetRunsAsync(
        Guid routineId,
        int limit,
        CancellationToken cancellationToken = default);

    // ROU-04 / ROU-07: enabled routines with this trigger, all households.
    Task<List<Routine>> GetEnabledByTriggerAsync(
        RoutineTriggerType triggerType,
        CancellationToken cancellationToken = default);

    /**
     * ROU-04: atomically marks a scheduled occurrence as handled.
     * Returns false if it was already handled (other tick or instance),
     * so each occurrence runs once.
     */
    Task<bool> TryClaimOccurrenceAsync(
        Guid routineId,
        DateTime occurrenceUtc,
        CancellationToken cancellationToken = default);

    /**
     * ROU-07: atomically moves the threshold side when it still matches
     * {@paramref expectedWasMet}. Returns false if another tick or instance
     * already changed it (so a crossing runs at most once).
     */
    Task<bool> TryTransitionThresholdStateAsync(
        Guid routineId,
        bool? expectedWasMet,
        bool thresholdMet,
        CancellationToken cancellationToken = default);

    Task AddAsync(Routine routine, CancellationToken cancellationToken = default);

    // Saves a tracked routine (children replaced by the caller).
    Task SaveAsync(CancellationToken cancellationToken = default);

    Task DeleteAsync(Routine routine, CancellationToken cancellationToken = default);

    Task AddRunAsync(RoutineRun run, CancellationToken cancellationToken = default);
}
