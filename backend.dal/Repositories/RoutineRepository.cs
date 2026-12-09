/**
 * Handles the database interactions for the routines and their runs.
 */

//
//  Imports
//

using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.EntityFrameworkCore;

namespace Backend.DAL.Repositories;

//
//  Class
//

public class RoutineRepository(
    AppDbContext db
) : IRoutineRepository
{
    //
    //  Methods
    //

    public Task<List<Routine>> GetByHouseholdAsync(
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        return this.WithChildren()
            .AsNoTracking()
            .Where(routine => routine.HouseholdId == householdId)
            .OrderBy(routine => routine.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<Routine?> GetAsync(
        Guid householdId,
        Guid routineId,
        CancellationToken cancellationToken = default)
    {
        return this.WithChildren()
            .SingleOrDefaultAsync(
                routine => routine.Id == routineId && routine.HouseholdId == householdId,
                cancellationToken);
    }

    public async Task<Dictionary<Guid, RoutineRun>> GetLastRunsAsync(
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        List<Guid> routineIds = await db.Routines
            .Where(routine => routine.HouseholdId == householdId)
            .Select(routine => routine.Id)
            .ToListAsync(cancellationToken);

        // Few routines per household: one small query each keeps it portable.
        var lastRuns = new Dictionary<Guid, RoutineRun>();
        foreach (Guid routineId in routineIds)
        {
            RoutineRun? run = await db.RoutineRuns
                .AsNoTracking()
                .Where(item => item.RoutineId == routineId)
                .OrderByDescending(item => item.StartedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (run is not null)
            {
                lastRuns[routineId] = run;
            }
        }

        return lastRuns;
    }

    public Task<List<RoutineRun>> GetRunsAsync(
        Guid routineId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        return db.RoutineRuns
            .AsNoTracking()
            .Where(run => run.RoutineId == routineId)
            .OrderByDescending(run => run.StartedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task<List<Routine>> GetEnabledByTriggerAsync(
        RoutineTriggerType triggerType,
        CancellationToken cancellationToken = default)
    {
        return this.WithChildren()
            .AsNoTracking()
            .Where(routine => routine.IsEnabled && routine.TriggerType == triggerType)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> TryClaimOccurrenceAsync(
        Guid routineId,
        DateTime occurrenceUtc,
        CancellationToken cancellationToken = default)
    {
        // Conditional update: only one caller can move the marker forward.
        int updated = await db.Routines
            .Where(routine => routine.Id == routineId
                && (routine.LastScheduledFor == null || routine.LastScheduledFor < occurrenceUtc))
            .ExecuteUpdateAsync(
                update => update.SetProperty(routine => routine.LastScheduledFor, occurrenceUtc),
                cancellationToken);

        return updated == 1;
    }

    public async Task<bool> TryTransitionThresholdStateAsync(
        Guid routineId,
        bool? expectedWasMet,
        bool thresholdMet,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Routine> query = db.Routines.Where(
            routine => routine.Id == routineId && routine.ThresholdWasMet == expectedWasMet);

        int updated = await query.ExecuteUpdateAsync(
            update => update.SetProperty(routine => routine.ThresholdWasMet, thresholdMet),
            cancellationToken);

        return updated == 1;
    }

    public async Task AddAsync(Routine routine, CancellationToken cancellationToken = default)
    {
        db.Routines.Add(routine);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task SaveAsync(CancellationToken cancellationToken = default)
    {
        return db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Routine routine, CancellationToken cancellationToken = default)
    {
        db.Routines.Remove(routine);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddRunAsync(RoutineRun run, CancellationToken cancellationToken = default)
    {
        db.RoutineRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
    }

    //
    //  Helpers
    //

    private IQueryable<Routine> WithChildren()
    {
        return db.Routines
            .Include(routine => routine.Conditions.OrderBy(condition => condition.Order))
            .Include(routine => routine.Actions.OrderBy(action => action.Order))
            .AsSplitQuery();
    }
}
