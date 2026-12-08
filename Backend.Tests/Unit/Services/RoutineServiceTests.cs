/**
 * Unit tests for RoutineService (ROU-01 to ROU-09).
 *
 * Repositories and devices are mocked; a fixed clock drives the
 * schedule (ROU-04) and the time windows (ROU-09).
 */

//
//  Imports
//

namespace Backend.Tests.Unit.Services;

using Backend.BLL;
using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.Extensions.Options;

using Moq;

//
//  Class
//

public class RoutineServiceTests
{
    //
    //  Properties
    //

    private readonly Mock<IRoutineRepository> routines = new();
    private readonly Mock<IHouseholdRepository> households = new();
    private readonly Mock<IDeviceRepository> devices = new();
    private readonly Mock<IDeviceService> deviceService = new();
    private readonly FixedClock clock = new(new DateTimeOffset(2026, 12, 8, 6, 32, 0, TimeSpan.Zero));

    private readonly Guid householdId = Guid.NewGuid();
    private readonly Guid userId = Guid.NewGuid();

    private readonly DeviceDetails lamp;
    private readonly DeviceDetails sensor;

    private static readonly DeviceState Online = new(DeviceStatus.Online, []);

    //
    //  Constructor
    //

    public RoutineServiceTests()
    {
        this.lamp = this.Device("Lampe", DeviceType.Light);
        this.sensor = this.Device("Capteur", DeviceType.Sensor);

        this.devices
            .Setup(r => r.GetDetailsByHouseholdAsync(this.householdId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([this.lamp, this.sensor]);
        this.deviceService
            .Setup(s => s.ApplyCommandAsync(It.IsAny<DeviceDetails>(), It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Online);
        this.routines
            .Setup(r => r.GetRunsAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    //
    //  Methods — ROU-01 / ROU-05 validation
    //

    [Fact]
    public async Task Create_AsMember_ShouldThrowForbidden()
    {
        this.SetupRole(HouseholdRole.Member);

        await Assert.ThrowsAsync<ForbiddenException>(() => this.CreateAsync(this.ManualRoutine()));
        this.routines.Verify(r => r.AddAsync(It.IsAny<Routine>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_WithoutAction_ShouldThrowBadRequest()
    {
        this.SetupRole(HouseholdRole.Admin);
        Routine definition = this.ManualRoutine();
        definition.Actions.Clear();

        await Assert.ThrowsAsync<BadRequestException>(() => this.CreateAsync(definition));
    }

    [Fact]
    public async Task Create_WithActionTheDeviceCannotDo_ShouldThrowBadRequest()
    {
        this.SetupRole(HouseholdRole.Admin);
        Routine definition = this.ManualRoutine();
        definition.Actions[0].DeviceId = this.sensor.Device.Id;

        await Assert.ThrowsAsync<BadRequestException>(() => this.CreateAsync(definition));
    }

    [Fact]
    public async Task Create_WithDeviceOfAnotherHousehold_ShouldThrowNotFound()
    {
        this.SetupRole(HouseholdRole.Admin);
        Routine definition = this.ManualRoutine();
        definition.Actions[0].DeviceId = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() => this.CreateAsync(definition));
    }

    [Fact]
    public async Task Create_ThresholdWithEqualsOperator_ShouldThrowBadRequest()
    {
        this.SetupRole(HouseholdRole.Admin);
        Routine definition = this.ManualRoutine();
        definition.TriggerType = RoutineTriggerType.SensorThreshold;
        definition.TriggerDeviceId = this.sensor.Device.Id;
        definition.TriggerReadingKey = "temperature";
        definition.TriggerOperator = ComparisonOperator.Equals;
        definition.TriggerValue = 20;

        await Assert.ThrowsAsync<BadRequestException>(() => this.CreateAsync(definition));
    }

    [Fact]
    public async Task Create_AsAdmin_ShouldSaveTrimmedRoutineWithOrderedActions()
    {
        this.SetupRole(HouseholdRole.Admin);
        Routine? saved = null;
        this.routines
            .Setup(r => r.AddAsync(It.IsAny<Routine>(), It.IsAny<CancellationToken>()))
            .Callback<Routine, CancellationToken>((routine, _) => saved = routine);
        Routine definition = this.ManualRoutine();
        this.lamp.Model.SupportsColor = true;
        definition.Name = "  Bonne nuit  ";
        definition.Actions.Add(new RoutineAction { DeviceId = this.lamp.Device.Id, Color = "#ff0000" });

        RoutineView view = await this.CreateAsync(definition);

        Assert.NotNull(saved);
        Assert.Equal("Bonne nuit", saved!.Name);
        Assert.Equal(this.householdId, saved.HouseholdId);
        Assert.Equal([0, 1], saved.Actions.Select(action => action.Order));
        Assert.Equal("#FF0000", saved.Actions[1].Color);
        Assert.Equal("Lampe", view.DeviceNames[this.lamp.Device.Id]);
    }

    //
    //  Methods — ROU-03 / ROU-09 execution
    //

    [Fact]
    public async Task RunManually_WhenDisabled_ShouldStillRunAllActions()
    {
        this.SetupRole(HouseholdRole.Member);
        Routine routine = this.SetupStoredRoutine(this.ManualRoutine());
        routine.IsEnabled = false;

        RoutineRun run = await this.service.RunManuallyAsync(this.userId, this.householdId, routine.Id);

        Assert.Equal(RoutineRunStatus.Success, run.Status);
        Assert.Equal(RoutineRunOrigin.Manual, run.Origin);
        Assert.Equal(this.userId, run.TriggeredByUserId);
        RoutineActionResult result = Assert.Single(run.Results);
        Assert.True(result.Success);
        Assert.Equal("éteint", result.Message);
        this.routines.Verify(r => r.AddRunAsync(run, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Run_WhenOneActionFails_ShouldReportPartialFailure()
    {
        this.SetupRole(HouseholdRole.Member);
        DeviceDetails other = this.Device("Lampe 2", DeviceType.Light);
        Routine routine = this.SetupStoredRoutine(this.ManualRoutine());
        routine.Actions.Add(new RoutineAction { DeviceId = other.Device.Id, Order = 1, Power = true });
        this.deviceService
            .Setup(s => s.ApplyCommandAsync(other, It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConflictException("« Lampe 2 » est hors ligne."));

        RoutineRun run = await this.service.RunManuallyAsync(this.userId, this.householdId, routine.Id);

        Assert.Equal(RoutineRunStatus.PartialFailure, run.Status);
        Assert.False(run.Results[1].Success);
        Assert.Equal("« Lampe 2 » est hors ligne.", run.Results[1].Message);
    }

    [Fact]
    public async Task Run_OutsideTimeWindow_ShouldNotRunActions()
    {
        this.SetupRole(HouseholdRole.Member);
        Routine routine = this.SetupStoredRoutine(this.ManualRoutine());
        // 07:32 in Paris: outside 22:00-06:00.
        routine.Conditions.Add(new RoutineCondition
        {
            Type = RoutineConditionType.TimeWindow,
            From = new TimeOnly(22, 0),
            To = new TimeOnly(6, 0)
        });

        RoutineRun run = await this.service.RunManuallyAsync(this.userId, this.householdId, routine.Id);

        Assert.Equal(RoutineRunStatus.ConditionsNotMet, run.Status);
        Assert.Contains("22:00-06:00", run.Message);
        this.VerifyNoCommand();
    }

    [Theory]
    [InlineData("23.5", ComparisonOperator.Above, "22", true)]
    [InlineData("21", ComparisonOperator.Above, "22", false)]
    [InlineData("on", ComparisonOperator.Equals, "ON", true)]
    public async Task Run_WithDeviceCondition_ShouldOnlyRunWhenItHolds(
        string current,
        ComparisonOperator op,
        string expected,
        bool runs)
    {
        this.SetupRole(HouseholdRole.Member);
        Routine routine = this.SetupStoredRoutine(this.ManualRoutine());
        routine.Conditions.Add(new RoutineCondition
        {
            Type = RoutineConditionType.DeviceValue,
            DeviceId = this.sensor.Device.Id,
            ReadingKey = "temperature",
            Operator = op,
            Value = expected
        });
        this.SetupReading(this.sensor, "temperature", current);

        RoutineRun run = await this.service.RunManuallyAsync(this.userId, this.householdId, routine.Id);

        Assert.Equal(runs ? RoutineRunStatus.Success : RoutineRunStatus.ConditionsNotMet, run.Status);
    }

    [Fact]
    public async Task Run_WhenConditionDeviceDeleted_ShouldNotRun()
    {
        this.SetupRole(HouseholdRole.Member);
        Routine routine = this.SetupStoredRoutine(this.ManualRoutine());
        routine.Conditions.Add(new RoutineCondition
        {
            Type = RoutineConditionType.DeviceValue,
            DeviceId = null,
            ReadingKey = "temperature",
            Operator = ComparisonOperator.Above,
            Value = "20"
        });

        RoutineRun run = await this.service.RunManuallyAsync(this.userId, this.householdId, routine.Id);

        Assert.Equal(RoutineRunStatus.ConditionsNotMet, run.Status);
        this.VerifyNoCommand();
    }

    //
    //  Methods — ROU-04 schedule
    //

    [Fact]
    public async Task Schedule_DueOccurrence_ShouldRunOnce()
    {
        // Now 07:32 in Paris, routine at 07:30.
        Routine routine = this.ScheduledRoutine(new TimeOnly(7, 30));
        this.routines
            .SetupSequence(r => r.TryClaimOccurrenceAsync(routine.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true)
            .ReturnsAsync(false);

        int first = await this.service.RunDueScheduledRoutinesAsync();
        int second = await this.service.RunDueScheduledRoutinesAsync();

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        this.routines.Verify(
            r => r.TryClaimOccurrenceAsync(routine.Id, new DateTime(2026, 12, 8, 6, 30, 0, DateTimeKind.Utc), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        this.routines.Verify(
            r => r.AddRunAsync(It.Is<RoutineRun>(run => run.Origin == RoutineRunOrigin.Schedule), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData(7, 45, 0)]                  // later today: not due yet (yesterday's was before creation)
    [InlineData(7, 0, 0)]                   // 32 min late: missed beyond the 10 min grace
    public async Task Schedule_NotDueOrMissed_ShouldNotRun(int hour, int minute, int expected)
    {
        this.ScheduledRoutine(new TimeOnly(hour, minute));

        int ran = await this.service.RunDueScheduledRoutinesAsync();

        Assert.Equal(expected, ran);
        this.VerifyNoClaim();
    }

    [Fact]
    public async Task Schedule_OnAnotherDay_ShouldNotRun()
    {
        // 8 December 2026 is a Tuesday.
        Routine routine = this.ScheduledRoutine(new TimeOnly(7, 30));
        routine.ScheduleDays = 1 << (int)DayOfWeek.Monday;

        await this.service.RunDueScheduledRoutinesAsync();

        this.VerifyNoClaim();
    }

    [Fact]
    public async Task Schedule_OccurrenceBeforeLastChange_ShouldNotRun()
    {
        Routine routine = this.ScheduledRoutine(new TimeOnly(7, 30));
        routine.UpdatedAt = this.clock.GetUtcNow().UtcDateTime.AddMinutes(-1);

        await this.service.RunDueScheduledRoutinesAsync();

        this.VerifyNoClaim();
    }

    //
    //  Methods — ROU-07 threshold
    //

    [Theory]
    [InlineData(false, "25", true, true)]   // crossing: runs
    [InlineData(null, "25", true, false)]   // first observation: records only
    [InlineData(true, "25", null, false)]   // still above: nothing (no loop)
    [InlineData(true, "18", false, false)]  // back below: re-armed
    public async Task Threshold_ShouldRunOnlyOnCrossing(
        bool? wasMet,
        string value,
        bool? expectedStateUpdate,
        bool runs)
    {
        Routine routine = this.ThresholdRoutine(wasMet);
        this.SetupReading(this.sensor, "temperature", value);

        int ran = await this.service.CheckThresholdRoutinesAsync();

        Assert.Equal(runs ? 1 : 0, ran);
        if (expectedStateUpdate is bool state)
        {
            this.routines.Verify(
                r => r.TryTransitionThresholdStateAsync(
                    routine.Id, wasMet, state, It.IsAny<CancellationToken>()),
                Times.Once);
        }
        else
        {
            this.routines.Verify(
                r => r.TryTransitionThresholdStateAsync(
                    It.IsAny<Guid>(), It.IsAny<bool?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }
    }

    [Fact]
    public async Task Threshold_WhenSensorOffline_ShouldChangeNothing()
    {
        this.ThresholdRoutine(false);
        this.deviceService
            .Setup(s => s.ReadStateAsync(this.sensor, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeviceState(DeviceStatus.Offline, [new DeviceReading("temperature", "30")]));

        int ran = await this.service.CheckThresholdRoutinesAsync();

        Assert.Equal(0, ran);
        this.routines.Verify(
            r => r.TryTransitionThresholdStateAsync(
                It.IsAny<Guid>(), It.IsAny<bool?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    //
    //  Helpers
    //

    private RoutineService service => new(
        this.routines.Object,
        this.households.Object,
        this.devices.Object,
        this.deviceService.Object,
        this.clock,
        Options.Create(new RoutineConfig()));

    private Task<RoutineView> CreateAsync(Routine definition) =>
        this.service.CreateRoutineAsync(this.userId, this.householdId, definition);

    private Routine ManualRoutine() => new()
    {
        Id = Guid.NewGuid(),
        HouseholdId = this.householdId,
        Name = "Tout éteindre",
        IsEnabled = true,
        TriggerType = RoutineTriggerType.Manual,
        Actions = [new RoutineAction { DeviceId = this.lamp.Device.Id, Power = false }]
    };

    private Routine SetupStoredRoutine(Routine routine)
    {
        this.routines
            .Setup(r => r.GetAsync(this.householdId, routine.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(routine);
        return routine;
    }

    private Routine ScheduledRoutine(TimeOnly time)
    {
        Routine routine = this.ManualRoutine();
        routine.TriggerType = RoutineTriggerType.Schedule;
        routine.ScheduleTime = time;
        routine.UpdatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        this.routines
            .Setup(r => r.GetEnabledByTriggerAsync(RoutineTriggerType.Schedule, It.IsAny<CancellationToken>()))
            .ReturnsAsync([routine]);
        return routine;
    }

    private Routine ThresholdRoutine(bool? wasMet)
    {
        Routine routine = this.ManualRoutine();
        routine.TriggerType = RoutineTriggerType.SensorThreshold;
        routine.TriggerDeviceId = this.sensor.Device.Id;
        routine.TriggerReadingKey = "temperature";
        routine.TriggerOperator = ComparisonOperator.Above;
        routine.TriggerValue = 24;
        routine.ThresholdWasMet = wasMet;
        this.routines
            .Setup(r => r.GetEnabledByTriggerAsync(RoutineTriggerType.SensorThreshold, It.IsAny<CancellationToken>()))
            .ReturnsAsync([routine]);
        this.routines
            .Setup(r => r.TryTransitionThresholdStateAsync(
                routine.Id, It.IsAny<bool?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        return routine;
    }

    private DeviceDetails Device(string name, DeviceType type)
    {
        var details = new DeviceDetails
        {
            Device = new Device { Id = Guid.NewGuid(), HouseholdId = this.householdId, Name = name },
            Model = new CompatibleDevice { Id = Guid.NewGuid(), Type = type, IsActive = true }
        };
        this.devices
            .Setup(r => r.GetDetailsAsync(this.householdId, details.Device.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(details);
        return details;
    }

    private void SetupReading(DeviceDetails details, string key, string value)
    {
        this.deviceService
            .Setup(s => s.ReadStateAsync(details, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeviceState(DeviceStatus.Online, [new DeviceReading(key, value)]));
    }

    private void SetupRole(HouseholdRole role)
    {
        this.households
            .Setup(r => r.GetMemberAsync(this.householdId, this.userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdMember { HouseholdId = this.householdId, UserId = this.userId, Role = role });
    }

    private void VerifyNoCommand()
    {
        this.deviceService.Verify(
            s => s.ApplyCommandAsync(It.IsAny<DeviceDetails>(), It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private void VerifyNoClaim()
    {
        this.routines.Verify(
            r => r.TryClaimOccurrenceAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
