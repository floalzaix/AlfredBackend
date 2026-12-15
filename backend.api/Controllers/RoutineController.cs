/**
 * Controller for the routines of a household (ROU stories).
 *
 * Reads the current user id from the JWT ("sub" claim), turns the
 * DTOs into a Routine definition (parsing enums and times, 400 when
 * invalid) and delegates the business rules to the RoutineService.
 */

//
//  Imports
//

using Backend.API.DTOs;
using Backend.BLL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using System.Globalization;
using System.Security.Claims;

namespace Backend.API.Controllers;

//
//  Class
//

public class RoutineController(
    IRoutineService routineService
)
{
    //
    //  Methods
    //

    public async Task<IResult> GetRoutines(
        ClaimsPrincipal user, Guid householdId, CancellationToken cancellationToken)
    {
        List<RoutineView> routines = await routineService.GetRoutinesAsync(
            GetUserId(user), householdId, cancellationToken);

        return Results.Ok(routines.Select(ToResponse));
    }

    public async Task<IResult> GetRoutine(
        ClaimsPrincipal user, Guid householdId, Guid routineId, CancellationToken cancellationToken)
    {
        RoutineView routine = await routineService.GetRoutineAsync(
            GetUserId(user), householdId, routineId, cancellationToken);

        return Results.Ok(ToResponse(routine));
    }

    public async Task<IResult> CreateRoutine(
        ClaimsPrincipal user, Guid householdId, SaveRoutineRequestDTO request, CancellationToken cancellationToken)
    {
        RoutineView routine = await routineService.CreateRoutineAsync(
            GetUserId(user), householdId, ToDefinition(request), cancellationToken);

        return Results.Created(
            $"/api/households/{householdId}/routines/{routine.Routine.Id}",
            ToResponse(routine));
    }

    public async Task<IResult> UpdateRoutine(
        ClaimsPrincipal user, Guid householdId, Guid routineId, SaveRoutineRequestDTO request,
        CancellationToken cancellationToken)
    {
        RoutineView routine = await routineService.UpdateRoutineAsync(
            GetUserId(user), householdId, routineId, ToDefinition(request), cancellationToken);

        return Results.Ok(ToResponse(routine));
    }

    public async Task<IResult> DeleteRoutine(
        ClaimsPrincipal user, Guid householdId, Guid routineId, CancellationToken cancellationToken)
    {
        await routineService.DeleteRoutineAsync(GetUserId(user), householdId, routineId, cancellationToken);

        return Results.NoContent();
    }

    public async Task<IResult> SetStatus(
        ClaimsPrincipal user, Guid householdId, Guid routineId, SetRoutineStatusRequestDTO request,
        CancellationToken cancellationToken)
    {
        RoutineView routine = await routineService.SetEnabledAsync(
            GetUserId(user), householdId, routineId, request.IsEnabled!.Value, cancellationToken);

        return Results.Ok(ToResponse(routine));
    }

    public async Task<IResult> Run(
        ClaimsPrincipal user, Guid householdId, Guid routineId, CancellationToken cancellationToken)
    {
        RoutineRun run = await routineService.RunManuallyAsync(
            GetUserId(user), householdId, routineId, cancellationToken);

        return Results.Ok(ToResponse(run));
    }

    public async Task<IResult> GetRuns(
        ClaimsPrincipal user, Guid householdId, Guid routineId, CancellationToken cancellationToken)
    {
        List<RoutineRun> runs = await routineService.GetRunsAsync(
            GetUserId(user), householdId, routineId, cancellationToken);

        return Results.Ok(runs.Select(ToResponse));
    }

    //
    //  Helpers — request -> definition
    //

    private static Routine ToDefinition(SaveRoutineRequestDTO request)
    {
        RoutineTriggerDTO trigger = request.Trigger!;

        return new Routine
        {
            Name = request.Name,
            IsEnabled = request.IsEnabled,
            TriggerType = ParseEnum<RoutineTriggerType>(trigger.Type, "type de déclencheur"),
            ScheduleTime = ParseTime(trigger.Time),
            ScheduleDays = ParseDays(trigger.Days),
            TriggerDeviceId = trigger.DeviceId,
            TriggerReadingKey = trigger.ReadingKey,
            TriggerOperator = trigger.Operator is null
                ? null
                : ParseEnum<ComparisonOperator>(trigger.Operator, "opérateur"),
            TriggerValue = trigger.Value,
            Conditions = request.Conditions.Select(condition => new RoutineCondition
            {
                Type = ParseEnum<RoutineConditionType>(condition.Type, "type de condition"),
                DeviceId = condition.DeviceId,
                ReadingKey = condition.ReadingKey,
                Operator = condition.Operator is null
                    ? null
                    : ParseEnum<ComparisonOperator>(condition.Operator, "opérateur"),
                Value = condition.Value,
                From = ParseTime(condition.From),
                To = ParseTime(condition.To)
            }).ToList(),
            Actions = request.Actions.Select(action => new RoutineAction
            {
                DeviceId = action.DeviceId!.Value,
                Power = action.Power,
                Brightness = action.Brightness,
                Color = action.Color,
                Position = action.Position,
                Cycle = DeviceController.ParseCycle(action.Cycle),
                Program = action.Program,
                Target = action.Target
            }).ToList()
        };
    }

    private static TEnum ParseEnum<TEnum>(string value, string label) where TEnum : struct, Enum
    {
        return Enum.TryParse(value, ignoreCase: true, out TEnum parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new BadRequestException($"Valeur invalide pour le {label} : « {value} ».");
    }

    private static TimeOnly? ParseTime(string? value)
    {
        return value is null
            ? null
            : TimeOnly.ParseExact(value, "HH:mm", CultureInfo.InvariantCulture);
    }

    // Day names -> bit mask (1 << DayOfWeek); empty = every day.
    private static int ParseDays(IEnumerable<string> days)
    {
        int mask = 0;
        foreach (string day in days)
        {
            mask |= 1 << (int)ParseEnum<DayOfWeek>(day, "jour");
        }
        return mask;
    }

    //
    //  Helpers — responses
    //

    private static RoutineResponseDTO ToResponse(RoutineView view)
    {
        Routine routine = view.Routine;
        string? Name(Guid? id) => id is Guid deviceId ? view.DeviceNames.GetValueOrDefault(deviceId) : null;

        return new RoutineResponseDTO(
            routine.Id,
            routine.HouseholdId,
            routine.Name,
            routine.IsEnabled,
            new RoutineTriggerResponseDTO(
                routine.TriggerType.ToString(),
                routine.ScheduleTime?.ToString("HH:mm", CultureInfo.InvariantCulture),
                Enum.GetValues<DayOfWeek>()
                    .Where(day => (routine.ScheduleDays & (1 << (int)day)) != 0)
                    .Select(day => day.ToString())
                    .ToList(),
                routine.TriggerDeviceId,
                Name(routine.TriggerDeviceId),
                routine.TriggerReadingKey,
                routine.TriggerOperator?.ToString(),
                routine.TriggerValue),
            routine.Conditions.OrderBy(condition => condition.Order).Select(condition =>
                new RoutineConditionResponseDTO(
                    condition.Type.ToString(),
                    condition.DeviceId,
                    Name(condition.DeviceId),
                    condition.ReadingKey,
                    condition.Operator?.ToString(),
                    condition.Value,
                    condition.From?.ToString("HH:mm", CultureInfo.InvariantCulture),
                    condition.To?.ToString("HH:mm", CultureInfo.InvariantCulture))).ToList(),
            routine.Actions.OrderBy(action => action.Order).Select(action =>
                new RoutineActionResponseDTO(
                    action.DeviceId,
                    Name(action.DeviceId),
                    action.Power,
                    action.Brightness,
                    action.Color,
                    action.Position,
                    action.Cycle?.ToString(),
                    action.Program,
                    action.Target)).ToList(),
            routine.Actions.Count,
            view.LastRun is null ? null : ToResponse(view.LastRun),
            routine.CreatedAt);
    }

    private static RoutineRunResponseDTO ToResponse(RoutineRun run)
    {
        return new RoutineRunResponseDTO(
            run.Id,
            run.StartedAt,
            run.Origin.ToString(),
            run.Status.ToString(),
            run.Message,
            run.Results
                .Select(result => new RoutineActionResultResponseDTO(result.DeviceName, result.Success, result.Message))
                .ToList());
    }

    private static Guid GetUserId(ClaimsPrincipal user)
    {
        return Guid.TryParse(user.FindFirst("sub")?.Value, out Guid userId)
            ? userId
            : throw new UnauthorizedException();
    }
}
