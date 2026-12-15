/**
 * Service for the routines of a household (ROU stories).
 *
 * A routine reads "When <trigger>, if <conditions>, then <actions>".
 *
 * Access rules (HouseholdMember.Role), like the rest of the household:
 *   - not a member                -> 404
 *   - member, admin-only action   -> 403 (create, edit, delete, enable)
 * Members list, run and read the history of the routines.
 *
 * Product choice for ROU-06: a disabled routine never runs on its own
 * (schedule, threshold) but can still be run by hand.
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.Extensions.Options;

using System.Globalization;

namespace Backend.BLL.Services;

//
//  Class
//

public class RoutineService(
    IRoutineRepository routineRepository,
    IHouseholdRepository householdRepository,
    IDeviceRepository deviceRepository,
    IDeviceService deviceService,
    TimeProvider timeProvider,
    IOptions<RoutineConfig> routineConfig,
    // SUP-04; optional so unit tests can omit it.
    ISupervisionLogger? supervisionLogger = null
) : IRoutineService
{
    //
    //  Properties
    //

    private const int MaxActions = 20;
    private const int MaxConditions = 10;

    private readonly RoutineConfig config = routineConfig.Value;
    private readonly TimeZoneInfo timeZone =
        TimeZoneInfo.FindSystemTimeZoneById(routineConfig.Value.TimeZone);

    //
    //  Methods — reading (ROU-02, ROU-08)
    //

    public async Task<List<RoutineView>> GetRoutinesAsync(
        Guid userId,
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);

        List<Routine> routines = await routineRepository.GetByHouseholdAsync(
            householdId, cancellationToken);
        Dictionary<Guid, RoutineRun> lastRuns = await routineRepository.GetLastRunsAsync(
            householdId, cancellationToken);
        IReadOnlyDictionary<Guid, string> names = await this.DeviceNamesAsync(
            householdId, cancellationToken);

        return routines
            .Select(routine => new RoutineView(routine, names, lastRuns.GetValueOrDefault(routine.Id)))
            .ToList();
    }

    public async Task<RoutineView> GetRoutineAsync(
        Guid userId,
        Guid householdId,
        Guid routineId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        Routine routine = await this.GetRoutineOrThrowAsync(householdId, routineId, cancellationToken);

        return await this.ViewAsync(routine, cancellationToken);
    }

    public async Task<List<RoutineRun>> GetRunsAsync(
        Guid userId,
        Guid householdId,
        Guid routineId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        await this.GetRoutineOrThrowAsync(householdId, routineId, cancellationToken);

        return await routineRepository.GetRunsAsync(routineId, this.config.HistoryLimit, cancellationToken);
    }

    //
    //  Methods — editing (ROU-01, ROU-05, ROU-06)
    //

    public async Task<RoutineView> CreateRoutineAsync(
        Guid userId,
        Guid householdId,
        Routine definition,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId, userId, "Seul un administrateur du foyer peut créer une routine.", cancellationToken);

        await this.ValidateAsync(householdId, definition, cancellationToken);

        DateTime now = this.UtcNow();
        var routine = new Routine
        {
            Id = Guid.NewGuid(),
            HouseholdId = householdId,
            IsEnabled = definition.IsEnabled,
            CreatedAt = now
        };
        ApplyDefinition(routine, definition, now);

        await routineRepository.AddAsync(routine, cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Routine « {routine.Name} » créée.", userId, householdId, cancellationToken) ?? Task.CompletedTask);

        return await this.ViewAsync(routine, cancellationToken);
    }

    public async Task<RoutineView> UpdateRoutineAsync(
        Guid userId,
        Guid householdId,
        Guid routineId,
        Routine definition,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId, userId, "Seul un administrateur du foyer peut modifier une routine.", cancellationToken);

        Routine routine = await this.GetRoutineOrThrowAsync(householdId, routineId, cancellationToken);
        await this.ValidateAsync(householdId, definition, cancellationToken);

        ApplyDefinition(routine, definition, this.UtcNow());
        routine.IsEnabled = definition.IsEnabled;
        await routineRepository.SaveAsync(cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Routine « {routine.Name} » modifiée.", userId, householdId, cancellationToken) ?? Task.CompletedTask);

        return await this.ViewAsync(routine, cancellationToken);
    }

    public async Task DeleteRoutineAsync(
        Guid userId,
        Guid householdId,
        Guid routineId,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId, userId, "Seul un administrateur du foyer peut supprimer une routine.", cancellationToken);

        Routine routine = await this.GetRoutineOrThrowAsync(householdId, routineId, cancellationToken);
        await routineRepository.DeleteAsync(routine, cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Routine « {routine.Name} » supprimée.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
    }

    public async Task<RoutineView> SetEnabledAsync(
        Guid userId,
        Guid householdId,
        Guid routineId,
        bool isEnabled,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId, userId, "Seul un administrateur du foyer peut activer ou désactiver une routine.",
            cancellationToken);

        Routine routine = await this.GetRoutineOrThrowAsync(householdId, routineId, cancellationToken);

        if (routine.IsEnabled != isEnabled)
        {
            routine.IsEnabled = isEnabled;
            // Re-enabling must not catch up on what happened meanwhile.
            routine.UpdatedAt = this.UtcNow();
            routine.ThresholdWasMet = null;
            await routineRepository.SaveAsync(cancellationToken);
            await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Routine « {routine.Name} » modifiée.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
        }

        return await this.ViewAsync(routine, cancellationToken);
    }

    //
    //  Methods — running (ROU-03, ROU-04, ROU-07)
    //

    // ROU-03 (+ ROU-06 choice: allowed even when disabled).
    public async Task<RoutineRun> RunManuallyAsync(
        Guid userId,
        Guid householdId,
        Guid routineId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        Routine routine = await this.GetRoutineOrThrowAsync(householdId, routineId, cancellationToken);

        return await this.ExecuteAsync(routine, RoutineRunOrigin.Manual, userId, cancellationToken);
    }

    /**
     * ROU-04: runs each enabled schedule routine at its configured local
     * time, once per occurrence. The occurrence is claimed in the
     * database before running, so two ticks (or two servers) cannot run
     * it twice. An occurrence missed for longer than the grace period
     * (server down) is skipped rather than run late, and an occurrence
     * before the routine was created or last changed never runs.
     */
    public async Task<int> RunDueScheduledRoutinesAsync(CancellationToken cancellationToken = default)
    {
        DateTime nowUtc = this.UtcNow();
        int ran = 0;

        foreach (Routine routine in await routineRepository.GetEnabledByTriggerAsync(
                     RoutineTriggerType.Schedule, cancellationToken))
        {
            DateTime? occurrence = this.LastOccurrenceUtc(routine, nowUtc);
            if (occurrence is null
                || occurrence <= routine.UpdatedAt
                || nowUtc - occurrence > TimeSpan.FromMinutes(this.config.MissedRunGraceMinutes)
                || (routine.LastScheduledFor is DateTime last && last >= occurrence))
            {
                continue;
            }

            if (await routineRepository.TryClaimOccurrenceAsync(routine.Id, occurrence.Value, cancellationToken))
            {
                await this.ExecuteAsync(routine, RoutineRunOrigin.Schedule, null, cancellationToken);
                ran++;
            }
        }

        return ran;
    }

    /**
     * ROU-07: runs a threshold routine when its sensor crosses the
     * threshold (false -> true), not while it stays beyond it. It is
     * re-armed once the value goes back. The first observation only
     * records the side (a routine created while already above does not
     * fire). Offline sensors and missing values change nothing.
     */
    public async Task<int> CheckThresholdRoutinesAsync(CancellationToken cancellationToken = default)
    {
        int ran = 0;

        foreach (Routine routine in await routineRepository.GetEnabledByTriggerAsync(
                     RoutineTriggerType.SensorThreshold, cancellationToken))
        {
            if (routine.TriggerDeviceId is not Guid deviceId
                || routine.TriggerOperator is not ComparisonOperator op
                || routine.TriggerValue is not double threshold
                || routine.TriggerReadingKey is null)
            {
                continue;
            }

            DeviceDetails? sensor = await deviceRepository.GetDetailsAsync(
                routine.HouseholdId, deviceId, cancellationToken);
            if (sensor is null)
            {
                continue;
            }

            DeviceState state = await deviceService.ReadStateAsync(sensor, cancellationToken);
            string? value = ReadingValue(state, routine.TriggerReadingKey);
            if (state.Status != DeviceStatus.Online || !TryParseNumber(value, out double current))
            {
                continue;
            }

            bool met = op == ComparisonOperator.Above ? current > threshold : current < threshold;
            if (met == routine.ThresholdWasMet)
            {
                continue;
            }

            bool? priorMet = routine.ThresholdWasMet;
            if (!await routineRepository.TryTransitionThresholdStateAsync(
                    routine.Id, priorMet, met, cancellationToken))
            {
                continue;
            }

            if (met && priorMet == false)
            {
                await this.ExecuteAsync(routine, RoutineRunOrigin.Threshold, null, cancellationToken);
                ran++;
            }
        }

        return ran;
    }

    /**
     * Checks the conditions (ROU-09), then runs the actions in order.
     * A failing action does not stop the others; each result is kept
     * in the run (ROU-03 result, ROU-08 history).
     */
    private async Task<RoutineRun> ExecuteAsync(
        Routine routine,
        RoutineRunOrigin origin,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        var run = new RoutineRun
        {
            Id = Guid.NewGuid(),
            RoutineId = routine.Id,
            StartedAt = this.UtcNow(),
            Origin = origin,
            TriggeredByUserId = userId
        };

        string? unmet = await this.FirstUnmetConditionAsync(routine, cancellationToken);
        if (unmet is not null)
        {
            run.Status = RoutineRunStatus.ConditionsNotMet;
            run.Message = $"Condition non remplie : {unmet}";
        }
        else if (routine.Actions.Count == 0)
        {
            // All its devices were deleted (APP-06).
            run.Status = RoutineRunStatus.Failure;
            run.Message = "Cette routine n'a plus aucune action.";
        }
        else
        {
            foreach (RoutineAction action in routine.Actions.OrderBy(item => item.Order))
            {
                run.Results.Add(await this.RunActionAsync(routine.HouseholdId, action, cancellationToken));
            }

            int succeeded = run.Results.Count(result => result.Success);
            run.Status = succeeded == run.Results.Count ? RoutineRunStatus.Success
                : succeeded == 0 ? RoutineRunStatus.Failure
                : RoutineRunStatus.PartialFailure;
        }

        await routineRepository.AddRunAsync(run, cancellationToken);

        // NOT-03: successful and automatic runs are also household activity.
        if (supervisionLogger is not null)
        {
            string failures = string.Join(" ; ", run.Results
                .Select(result => $"{result.DeviceName} : {result.Message}"));
            await supervisionLogger.LogAsync(
                SupervisionLogType.Routine,
                run.Status == RoutineRunStatus.Failure ? SupervisionLogLevel.Error :
                    run.Status == RoutineRunStatus.PartialFailure ? SupervisionLogLevel.Warning : SupervisionLogLevel.Info,
                $"Routine « {routine.Name} » ({run.Origin}) : {run.Message ?? failures}",
                userId,
                routine.HouseholdId,
                cancellationToken);
        }
        return run;
    }

    private async Task<RoutineActionResult> RunActionAsync(
        Guid householdId,
        RoutineAction action,
        CancellationToken cancellationToken)
    {
        DeviceDetails? details = await deviceRepository.GetDetailsAsync(
            householdId, action.DeviceId, cancellationToken);
        if (details is null)
        {
            return new RoutineActionResult { DeviceName = "Appareil supprimé", Message = "Appareil introuvable." };
        }

        try
        {
            await deviceService.ApplyCommandAsync(details, ToCommand(action), cancellationToken);
            return new RoutineActionResult
            {
                DeviceName = details.Device.Name,
                Success = true,
                Message = Describe(action)
            };
        }
        catch (AppException ex)
        {
            // Offline device, broker down, command refused…
            return new RoutineActionResult { DeviceName = details.Device.Name, Message = ex.Message };
        }
    }

    // ROU-09: all conditions must hold. Returns the first one that does not.
    private async Task<string?> FirstUnmetConditionAsync(Routine routine, CancellationToken cancellationToken)
    {
        TimeOnly now = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(this.UtcNow(), this.timeZone));

        foreach (RoutineCondition condition in routine.Conditions.OrderBy(item => item.Order))
        {
            if (condition.Type == RoutineConditionType.TimeWindow)
            {
                TimeOnly from = condition.From!.Value;
                TimeOnly to = condition.To!.Value;
                bool inside = from < to ? now >= from && now < to : now >= from || now < to;
                if (!inside)
                {
                    return $"en dehors de la plage {from:HH\\:mm}-{to:HH\\:mm}";
                }
                continue;
            }

            if (condition.DeviceId is not Guid deviceId)
            {
                return "l'appareil de la condition a été supprimé";
            }

            DeviceDetails? details = await deviceRepository.GetDetailsAsync(
                routine.HouseholdId, deviceId, cancellationToken);
            if (details is null)
            {
                return "l'appareil de la condition a été supprimé";
            }

            DeviceState state = await deviceService.ReadStateAsync(details, cancellationToken);
            string? value = ReadingValue(state, condition.ReadingKey!);
            if (state.Status != DeviceStatus.Online || value is null)
            {
                return $"« {details.Device.Name} » est hors ligne ou sans valeur « {condition.ReadingKey} »";
            }

            if (!Compare(value, condition.Operator!.Value, condition.Value!))
            {
                return $"« {details.Device.Name} » : {condition.ReadingKey} = {value}";
            }
        }

        return null;
    }

    //
    //  Helpers — validation
    //

    // 400 for an invalid definition; 404 for a device of another household.
    private async Task ValidateAsync(Guid householdId, Routine definition, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            throw new BadRequestException("Le nom de la routine est obligatoire.");
        }
        if (definition.Actions.Count == 0)
        {
            throw new BadRequestException("Une routine doit contenir au moins une action.");
        }
        if (definition.Actions.Count > MaxActions || definition.Conditions.Count > MaxConditions)
        {
            throw new BadRequestException(
                $"Une routine contient au plus {MaxActions} actions et {MaxConditions} conditions.");
        }

        Dictionary<Guid, DeviceDetails> devices = (await deviceRepository
                .GetDetailsByHouseholdAsync(householdId, cancellationToken))
            .ToDictionary(details => details.Device.Id);

        DeviceDetails DeviceOrThrow(Guid? id) =>
            id is Guid deviceId && devices.TryGetValue(deviceId, out DeviceDetails? details)
                ? details
                : throw new NotFoundException("Un appareil de la routine est introuvable dans ce foyer.");

        switch (definition.TriggerType)
        {
            case RoutineTriggerType.Schedule:
                if (definition.ScheduleTime is null)
                {
                    throw new BadRequestException("L'heure du déclencheur horaire est obligatoire.");
                }
                if (definition.ScheduleDays is < 0 or > 127)
                {
                    throw new BadRequestException("Les jours du déclencheur horaire sont invalides.");
                }
                break;

            case RoutineTriggerType.SensorThreshold:
                DeviceOrThrow(definition.TriggerDeviceId);
                if (string.IsNullOrWhiteSpace(definition.TriggerReadingKey)
                    || definition.TriggerValue is null
                    || definition.TriggerOperator is not (ComparisonOperator.Above or ComparisonOperator.Below))
                {
                    throw new BadRequestException(
                        "Un déclencheur sur seuil demande un capteur, une mesure, « au-dessus » ou « en dessous » et une valeur.");
                }
                break;
        }

        foreach (RoutineCondition condition in definition.Conditions)
        {
            if (condition.Type == RoutineConditionType.TimeWindow)
            {
                if (condition.From is null || condition.To is null || condition.From == condition.To)
                {
                    throw new BadRequestException("Une plage horaire demande un début et une fin différents.");
                }
                continue;
            }

            DeviceOrThrow(condition.DeviceId);
            if (string.IsNullOrWhiteSpace(condition.ReadingKey)
                || condition.Operator is null
                || string.IsNullOrWhiteSpace(condition.Value)
                || (condition.Operator != ComparisonOperator.Equals && !TryParseNumber(condition.Value, out _)))
            {
                throw new BadRequestException(
                    "Une condition sur un appareil demande une mesure, un opérateur et une valeur (numérique pour « au-dessus » / « en dessous »).");
            }
        }

        foreach (RoutineAction action in definition.Actions)
        {
            CompatibleDevice model = DeviceOrThrow(action.DeviceId).Model;
            DeviceCapabilities.EnsureSupported(model, ToCommand(action));

            // EVO-03: keep the catalog's spelling ("eco" -> "Eco").
            if (action.Program is not null)
            {
                action.Program = ApplianceCatalog.FindProgram(model.Type, action.Program)!.Name;
            }
        }
    }

    // Copies a validated definition; children are replaced (orphans
    // deleted). Child ids are left empty so EF inserts them as new rows.
    private static void ApplyDefinition(Routine routine, Routine definition, DateTime nowUtc)
    {
        routine.Name = definition.Name.Trim();
        routine.TriggerType = definition.TriggerType;

        bool schedule = definition.TriggerType == RoutineTriggerType.Schedule;
        bool threshold = definition.TriggerType == RoutineTriggerType.SensorThreshold;
        routine.ScheduleTime = schedule ? definition.ScheduleTime : null;
        routine.ScheduleDays = schedule ? definition.ScheduleDays : 0;
        routine.TriggerDeviceId = threshold ? definition.TriggerDeviceId : null;
        routine.TriggerReadingKey = threshold ? definition.TriggerReadingKey!.Trim().ToLowerInvariant() : null;
        routine.TriggerOperator = threshold ? definition.TriggerOperator : null;
        routine.TriggerValue = threshold ? definition.TriggerValue : null;

        // A changed trigger starts fresh: no catch-up, no stale side.
        routine.ThresholdWasMet = null;
        routine.LastScheduledFor = null;
        routine.UpdatedAt = nowUtc;

        routine.Conditions.Clear();
        routine.Conditions.AddRange(definition.Conditions.Select((condition, index) => new RoutineCondition
        {
            RoutineId = routine.Id,
            Order = index,
            Type = condition.Type,
            DeviceId = condition.Type == RoutineConditionType.DeviceValue ? condition.DeviceId : null,
            ReadingKey = condition.Type == RoutineConditionType.DeviceValue
                ? condition.ReadingKey!.Trim().ToLowerInvariant() : null,
            Operator = condition.Type == RoutineConditionType.DeviceValue ? condition.Operator : null,
            Value = condition.Type == RoutineConditionType.DeviceValue ? condition.Value!.Trim() : null,
            From = condition.Type == RoutineConditionType.TimeWindow ? condition.From : null,
            To = condition.Type == RoutineConditionType.TimeWindow ? condition.To : null
        }));

        routine.Actions.Clear();
        routine.Actions.AddRange(definition.Actions.Select((action, index) => new RoutineAction
        {
            RoutineId = routine.Id,
            Order = index,
            DeviceId = action.DeviceId,
            Power = action.Power,
            Brightness = action.Brightness,
            Color = action.Color?.ToUpperInvariant(),
            Position = action.Position,
            Cycle = action.Cycle,
            Program = action.Program,
            Target = action.Target
        }));
    }

    //
    //  Helpers — schedule
    //

    // Most recent local occurrence <= now on an allowed day, as UTC.
    private DateTime? LastOccurrenceUtc(Routine routine, DateTime nowUtc)
    {
        if (routine.ScheduleTime is not TimeOnly time)
        {
            return null;
        }

        DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, this.timeZone);
        DateTime candidate = localNow.Date + time.ToTimeSpan();
        if (candidate > localNow)
        {
            candidate = candidate.AddDays(-1);
        }

        int dayBit = 1 << (int)candidate.DayOfWeek;
        if (routine.ScheduleDays != 0 && (routine.ScheduleDays & dayBit) == 0)
        {
            return null;
        }

        // Spring-forward gap: that local time does not exist, run an hour later.
        if (this.timeZone.IsInvalidTime(candidate))
        {
            candidate = candidate.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(candidate, DateTimeKind.Unspecified), this.timeZone);
    }

    //
    //  Helpers — misc
    //

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;

    private static DeviceCommand ToCommand(RoutineAction action) =>
        new(action.Power, action.Brightness, action.Color, action.Position,
            action.Cycle, action.Program, action.Target);

    private static string Describe(RoutineAction action)
    {
        var parts = new List<string>();
        if (action.Power is bool power)
        {
            parts.Add(power ? "allumé" : "éteint");
        }
        if (action.Brightness is int brightness)
        {
            parts.Add($"luminosité {brightness} %");
        }
        if (action.Color is string color)
        {
            parts.Add($"couleur {color}");
        }
        if (action.Position is int position)
        {
            parts.Add($"ouverture {position} %");
        }
        // EVO-03
        if (action.Cycle is ApplianceCycleAction cycle)
        {
            parts.Add(cycle switch
            {
                ApplianceCycleAction.Start => $"programme « {action.Program} » lancé",
                ApplianceCycleAction.Pause => "cycle mis en pause",
                ApplianceCycleAction.Resume => "cycle repris",
                _ => "cycle arrêté"
            });
        }
        if (action.Target is double target)
        {
            parts.Add($"consigne {target.ToString(System.Globalization.CultureInfo.InvariantCulture)} °C");
        }
        return string.Join(", ", parts);
    }

    private static string? ReadingValue(DeviceState state, string key) =>
        state.Readings.FirstOrDefault(reading => reading.Key == key)?.Value;

    private static bool TryParseNumber(string? value, out double number) =>
        double.TryParse(value?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number);

    // Above / Below compare numbers; Equals compares text (e.g. "on").
    private static bool Compare(string actual, ComparisonOperator op, string expected)
    {
        bool numbers = TryParseNumber(actual, out double a) & TryParseNumber(expected, out double b);

        return op switch
        {
            ComparisonOperator.Above => numbers && a > b,
            ComparisonOperator.Below => numbers && a < b,
            _ => numbers ? a == b : string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)
        };
    }

    private async Task<RoutineView> ViewAsync(Routine routine, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<Guid, string> names = await this.DeviceNamesAsync(
            routine.HouseholdId, cancellationToken);
        List<RoutineRun> runs = await routineRepository.GetRunsAsync(routine.Id, 1, cancellationToken);

        return new RoutineView(routine, names, runs.FirstOrDefault());
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DeviceNamesAsync(
        Guid householdId,
        CancellationToken cancellationToken)
    {
        return (await deviceRepository.GetDetailsByHouseholdAsync(householdId, cancellationToken))
            .ToDictionary(details => details.Device.Id, details => details.Device.Name);
    }

    private async Task<Routine> GetRoutineOrThrowAsync(
        Guid householdId,
        Guid routineId,
        CancellationToken cancellationToken)
    {
        return await routineRepository.GetAsync(householdId, routineId, cancellationToken)
            ?? throw new NotFoundException("Routine introuvable.");
    }

    private async Task GetAdminOrThrowAsync(
        Guid householdId,
        Guid userId,
        string forbiddenMessage,
        CancellationToken cancellationToken)
    {
        HouseholdMember member = await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        if (member.Role != HouseholdRole.Admin)
        {
            throw new ForbiddenException(forbiddenMessage);
        }
    }

    private async Task<HouseholdMember> GetMemberOrThrowAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await householdRepository.GetMemberAsync(householdId, userId, cancellationToken)
            ?? throw new NotFoundException("Foyer introuvable.");
    }
}
