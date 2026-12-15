/**
 * Unit tests for the household appliances (EVO-03): simulated cycles
 * with a controllable clock, fridge temperature and command rules.
 */

//
//  Imports
//

namespace Backend.Tests.Unit.Services;

using Backend.BLL.Services;
using Backend.Models;
using Backend.Models.Exceptions;

//
//  Class
//

public class ApplianceTests
{
    //
    //  Properties
    //

    private readonly MovableClock clock = new(new DateTimeOffset(2026, 12, 15, 20, 0, 0, TimeSpan.Zero));
    private readonly SimulatedDeviceProtocol protocol;
    private readonly Device device = new() { Id = Guid.NewGuid(), Name = "Lave-linge" };
    private readonly CompatibleDevice washer = new() { Type = DeviceType.WashingMachine };

    public ApplianceTests()
    {
        this.protocol = new SimulatedDeviceProtocol(this.clock);
    }

    //
    //  Methods — simulated cycle
    //

    [Fact]
    public async Task Cycle_ShouldRunForTheProgramDurationThenFinish()
    {
        DeviceState started = await this.SendAsync(ApplianceCycleAction.Start, "Rapide 15'");
        Assert.Equal("running", Reading(started, "cycle"));
        Assert.Equal("15", Reading(started, "remaining"));

        this.clock.Advance(TimeSpan.FromMinutes(6));
        DeviceState midway = await this.protocol.GetStateAsync(this.device, this.washer);
        Assert.Equal("9", Reading(midway, "remaining"));
        Assert.Equal("40", Reading(midway, "progress"));

        this.clock.Advance(TimeSpan.FromMinutes(10));
        DeviceState done = await this.protocol.GetStateAsync(this.device, this.washer);
        Assert.Equal("finished", Reading(done, "cycle"));
        Assert.Equal("0", Reading(done, "remaining"));
        Assert.Equal("100", Reading(done, "progress"));
    }

    [Fact]
    public async Task Pause_ShouldNotCountTheTimeSpentPaused()
    {
        await this.SendAsync(ApplianceCycleAction.Start, "Rapide 15'");
        this.clock.Advance(TimeSpan.FromMinutes(5));
        DeviceState paused = await this.SendAsync(ApplianceCycleAction.Pause);
        Assert.Equal("paused", Reading(paused, "cycle"));

        this.clock.Advance(TimeSpan.FromHours(1));
        DeviceState resumed = await this.SendAsync(ApplianceCycleAction.Resume);

        Assert.Equal("running", Reading(resumed, "cycle"));
        Assert.Equal("10", Reading(resumed, "remaining"));
    }

    [Fact]
    public async Task ImpossibleMoves_ShouldBeRefused()
    {
        await Assert.ThrowsAsync<ConflictException>(() => this.SendAsync(ApplianceCycleAction.Pause));
        await Assert.ThrowsAsync<ConflictException>(() => this.SendAsync(ApplianceCycleAction.Resume));

        await this.SendAsync(ApplianceCycleAction.Start, "Coton 40°");
        await Assert.ThrowsAsync<ConflictException>(() => this.SendAsync(ApplianceCycleAction.Start, "Délicat"));
    }

    [Fact]
    public async Task Stop_ShouldBringTheMachineBackToIdle_AndAllowANewCycleAfterFinishing()
    {
        await this.SendAsync(ApplianceCycleAction.Start, "Coton 40°");
        DeviceState stopped = await this.SendAsync(ApplianceCycleAction.Stop);
        Assert.Equal([new DeviceReading("cycle", "idle")], stopped.Readings);

        await this.SendAsync(ApplianceCycleAction.Start, "Rapide 15'");
        this.clock.Advance(TimeSpan.FromMinutes(20));
        DeviceState again = await this.SendAsync(ApplianceCycleAction.Start, "Délicat");
        Assert.Equal("Délicat", Reading(again, "program"));
    }

    [Fact]
    public async Task Fridge_ShouldHoldItsTarget()
    {
        var fridge = new CompatibleDevice { Type = DeviceType.Fridge };

        DeviceState state = await this.protocol.SendCommandAsync(this.device, fridge, new DeviceCommand(Target: 6));

        Assert.Equal("6", Reading(state, "target"));
        double temperature = double.Parse(Reading(state, "temperature")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(temperature, 5.5, 6.5);
        Assert.NotNull(Reading(state, "freezer"));
    }

    //
    //  Methods — command rules (DeviceCapabilities)
    //

    [Theory]
    [InlineData(DeviceType.Fridge, ApplianceCycleAction.Start, "Eco", null)]           // no cycle on a fridge
    [InlineData(DeviceType.Dishwasher, ApplianceCycleAction.Start, "Coton 40°", null)] // washing program
    [InlineData(DeviceType.Dishwasher, ApplianceCycleAction.Start, null, null)]        // start without program
    [InlineData(DeviceType.Dishwasher, ApplianceCycleAction.Pause, "Eco", null)]       // program only at start
    [InlineData(DeviceType.Fridge, null, null, 12.0)]                                  // out of 1-8 °C
    [InlineData(DeviceType.Light, null, null, 4.0)]                                    // target on a lamp
    public void InvalidApplianceCommands_ShouldBeRejected(
        DeviceType type, ApplianceCycleAction? cycle, string? program, double? target)
    {
        Assert.Throws<BadRequestException>(() => DeviceCapabilities.EnsureSupported(
            new CompatibleDevice { Type = type },
            new DeviceCommand(Cycle: cycle, Program: program, Target: target)));
    }

    [Fact]
    public void ProgramNames_ShouldBeCaseInsensitive()
    {
        DeviceCapabilities.EnsureSupported(
            new CompatibleDevice { Type = DeviceType.Dishwasher },
            new DeviceCommand(Cycle: ApplianceCycleAction.Start, Program: "eco"));

        Assert.Equal("Eco", ApplianceCatalog.FindProgram(DeviceType.Dishwasher, " eco ")!.Name);
    }

    //
    //  Helpers
    //

    private Task<DeviceState> SendAsync(ApplianceCycleAction action, string? program = null) =>
        this.protocol.SendCommandAsync(this.device, this.washer, new DeviceCommand(Cycle: action, Program: program));

    private static string? Reading(DeviceState state, string key) =>
        state.Readings.FirstOrDefault(reading => reading.Key == key)?.Value;

    private sealed class MovableClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset now = start;

        public void Advance(TimeSpan by) => this.now += by;

        public override DateTimeOffset GetUtcNow() => this.now;
    }
}
