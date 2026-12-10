/** NOT-01/02/04: evaluate live observations, never cached sensor history or inferred heating. */
using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.Extensions.Logging;

namespace Backend.BLL.Services;

public class NotificationService(INotificationRepository repository, IHouseholdRepository households,
    IEnumerable<IDeviceProtocol> protocols, TimeProvider clock, ILogger<NotificationService> logger) : INotificationService
{
    public async Task EvaluateAsync(CancellationToken cancellationToken)
    {
        var observations = new List<DeviceWithState>();
        var devices = await repository.GetDevicesAsync(cancellationToken);
        foreach (var details in devices)
        {
            try
            {
                var protocol = protocols.First(p => p.Supports(details.Model.Protocol));
                observations.Add(new(details, await protocol.GetStateAsync(details.Device, details.Model, cancellationToken)));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) { logger.LogWarning(ex, "Notification observation failed for {DeviceId}", details.Device.Id); }
        }
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var observation in observations)
        {
            var device = observation.Details.Device;
            // A room is required: unassigned devices must never be treated as sharing a room.
            var thermostats = devices.Where(d => device.RoomId is not null &&
                d.Device.HouseholdId == device.HouseholdId && d.Device.RoomId == device.RoomId &&
                d.Model.Type == DeviceType.Thermostat).ToArray();
            var heatingStates = thermostats.Select(t => observations.FirstOrDefault(o =>
                o.Details.Device.Id == t.Device.Id)?.State).ToArray();
            bool? heating = heatingStates.Any(s => s?.Status == DeviceStatus.Online && IsTrue(s, "heating"))
                ? true : heatingStates.All(s => s?.Status == DeviceStatus.Online && IsFalse(s, "heating")) ? false : null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var state = await repository.GetStateAsync(device.Id, cancellationToken);
                var previous = state?.Revision;
                state ??= new NotificationState { DeviceId = device.Id };
                if (state.ObservedAt >= now) break;
                var events = Evaluate(observation, state, heating, now);
                state.Revision = Guid.NewGuid();
                state.ObservedAt = now;
                if (await repository.SaveAsync(state, previous, events, cancellationToken)) break;
            }
        }
    }

    public static List<HouseholdNotification> Evaluate(DeviceWithState observation, NotificationState state, bool? heating, DateTime now)
    {
        var events = new List<HouseholdNotification>();
        var device = observation.Details.Device;
        bool offline = observation.State.Status == DeviceStatus.Offline;
        if (offline && !state.Offline) Add("offline", $"« {device.Name} » est hors ligne.");
        state.Offline = offline;
        bool open = !offline && observation.Details.Model.Type == DeviceType.Sensor && IsTrue(observation.State, "windowOpen");
        if (!open)
        {
            state.WindowOpenedAt = null;
            state.WindowAlerted = false;
            state.HeatingAlerted = false;
            return events;
        }
        // Start at the first trustworthy observation; stale history cannot establish continuity.
        state.WindowOpenedAt ??= now;
        bool prolonged = now - state.WindowOpenedAt.Value > TimeSpan.FromMinutes(10);
        if (heating == true && !state.HeatingAlerted)
        {
            Add("window-heating", $"« {device.Name} » est ouverte alors que le chauffage de la pièce est allumé.");
            state.HeatingAlerted = true;
            // The combined warning covers the open-window warning for this open episode.
            state.WindowAlerted = true;
        }
        else if (prolonged && !state.WindowAlerted)
        {
            Add("window-open", $"« {device.Name} » est ouverte depuis plus de 10 minutes.");
            state.WindowAlerted = true;
        }
        // An unavailable thermostat is not proof that heating stopped.
        if (heating == false) state.HeatingAlerted = false;
        return events;

        void Add(string kind, string message) => events.Add(new HouseholdNotification
        {
            Id = Guid.NewGuid(),
            HouseholdId = device.HouseholdId,
            DeviceId = device.Id,
            OccurredAt = now,
            Kind = kind,
            Message = message
        });
    }

    private static bool IsTrue(DeviceState state, string key) => state.Readings.Any(r =>
        r.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && (r.Value.Equals("true", StringComparison.OrdinalIgnoreCase) || r.Value == "1" ||
            r.Value.Equals("on", StringComparison.OrdinalIgnoreCase) || r.Value.Equals("open", StringComparison.OrdinalIgnoreCase)));

    private static bool IsFalse(DeviceState state, string key) => state.Readings.Any(r =>
        r.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && (r.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ||
            r.Value == "0" || r.Value.Equals("off", StringComparison.OrdinalIgnoreCase)));

    public async Task<List<HouseholdNotification>> GetNotificationsAsync(Guid userId, Guid householdId, int offset, CancellationToken cancellationToken)
    {
        await RequireMember(userId, householdId, false, cancellationToken);
        return await repository.GetNotificationsAsync(householdId, offset, cancellationToken);
    }

    public async Task<List<HouseholdActivity>> GetActivityAsync(Guid userId, Guid householdId, int offset, CancellationToken cancellationToken)
    {
        await RequireMember(userId, householdId, true, cancellationToken);
        return await repository.GetActivityAsync(householdId, offset, cancellationToken);
    }

    private async Task RequireMember(Guid userId, Guid householdId, bool admin, CancellationToken cancellationToken)
    {
        var member = await households.GetMemberAsync(householdId, userId, cancellationToken)
            ?? throw new NotFoundException("Foyer introuvable.");
        if (admin && member.Role != HouseholdRole.Admin)
            throw new ForbiddenException("Le journal est réservé aux administrateurs du foyer.");
    }
}
