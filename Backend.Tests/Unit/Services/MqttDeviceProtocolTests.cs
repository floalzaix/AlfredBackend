/**
 * Unit tests for MqttDeviceProtocol (APP-07), without a broker.
 *
 * Covers topic / payload parsing, the online / offline status and
 * which driver DeviceService picks once MQTT is enabled.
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

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

//
//  Class
//

public class MqttDeviceProtocolTests
{
    //
    //  Properties
    //

    private readonly MqttDeviceProtocol protocol = CreateProtocol(enabled: true);

    private readonly Device device = new() { Id = Guid.NewGuid(), Name = "Prise" };

    private readonly CompatibleDevice plug = new()
    {
        Id = Guid.NewGuid(),
        Name = "Prise connectée",
        Type = DeviceType.Plug,
        Protocol = DeviceProtocol.Mqtt
    };

    //
    //  Methods
    //

    [Fact]
    public void Supports_ShouldOnlyClaimMqttWhenEnabled()
    {
        MqttDeviceProtocol disabled = CreateProtocol(enabled: false);

        Assert.True(this.protocol.Supports(DeviceProtocol.Mqtt));
        Assert.False(this.protocol.Supports(DeviceProtocol.Zigbee));
        Assert.False(disabled.Supports(DeviceProtocol.Mqtt));
    }

    [Fact]
    public async Task GetState_WhenDeviceNeverPublished_ShouldBeOffline()
    {
        DeviceState state = await this.protocol.GetStateAsync(this.device, this.plug);

        Assert.Equal(DeviceStatus.Offline, state.Status);
        Assert.Empty(state.Readings);
    }

    [Fact]
    public async Task HandleMessage_State_ShouldMapValuesAndUnits()
    {
        this.protocol.HandleMessage(
            $"alfred/devices/{this.device.Id}/state",
            """{"power": true, "Consumption": 42.5, "mode": "eco", "ignored": {"a": 1}}""");

        DeviceState state = await this.protocol.GetStateAsync(this.device, this.plug);

        Assert.Equal(DeviceStatus.Online, state.Status);
        Assert.Equal(
            [
                new DeviceReading("power", "on"),
                new DeviceReading("consumption", "42.5", "W"),
                new DeviceReading("mode", "eco")
            ],
            state.Readings.Select(reading => reading with { MeasuredAt = null }));
        Assert.All(state.Readings, reading => Assert.NotNull(reading.MeasuredAt));
    }

    [Fact]
    public async Task HandleMessage_ShouldPreserveMeasurementTimeWhileOffline()
    {
        this.protocol.HandleMessage($"alfred/devices/{this.device.Id}/state",
            """{"temperature":21.5,"measuredAt":"2026-12-01T10:15:00Z"}""");
        this.protocol.HandleMessage($"alfred/devices/{this.device.Id}/availability", "offline");
        var state = await this.protocol.GetStateAsync(this.device, this.plug);
        var reading = Assert.Single(state.Readings);
        Assert.Equal("temperature", reading.Key);
        Assert.Equal("°C", reading.Unit);
        Assert.Equal(new DateTime(2026, 12, 1, 10, 15, 0, DateTimeKind.Utc), reading.MeasuredAt);
        Assert.Equal(DeviceStatus.Offline, state.Status);
    }

    [Fact]
    public async Task HandleMessage_AvailabilityOffline_ShouldWinOverLastState()
    {
        this.protocol.HandleMessage($"alfred/devices/{this.device.Id}/state", """{"power": "on"}""");
        this.protocol.HandleMessage($"alfred/devices/{this.device.Id}/availability", "offline");

        DeviceState state = await this.protocol.GetStateAsync(this.device, this.plug);

        // Offline, but the last known values are still shown.
        Assert.Equal(DeviceStatus.Offline, state.Status);
        Assert.Single(state.Readings);
    }

    [Theory]
    [InlineData("other/devices/{id}/state", """{"power": "on"}""")]
    [InlineData("alfred/devices/not-a-guid/state", """{"power": "on"}""")]
    [InlineData("alfred/devices/{id}/state", "not json")]
    [InlineData("alfred/devices/{id}/state", "[1, 2]")]
    [InlineData("alfred/devices/{id}/availability", "maybe")]
    [InlineData("alfred/devices/{id}/set", """{"power": "on"}""")]
    public async Task HandleMessage_WithUnknownTopicOrInvalidPayload_ShouldBeIgnored(
        string topic,
        string payload)
    {
        this.protocol.HandleMessage(topic.Replace("{id}", this.device.Id.ToString()), payload);

        DeviceState state = await this.protocol.GetStateAsync(this.device, this.plug);

        Assert.Equal(DeviceStatus.Offline, state.Status);
        Assert.Empty(state.Readings);
    }

    [Fact]
    public async Task Disconnect_ShouldForgetTheDevice()
    {
        this.protocol.HandleMessage($"alfred/devices/{this.device.Id}/availability", "online");

        await this.protocol.DisconnectAsync(this.device);
        DeviceState state = await this.protocol.GetStateAsync(this.device, this.plug);

        Assert.Equal(DeviceStatus.Offline, state.Status);
    }

    [Fact]
    public async Task DeviceService_WhenMqttEnabled_ShouldUseMqttOnlyForMqttDevices()
    {
        Guid householdId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();
        var lamp = new CompatibleDevice { Id = Guid.NewGuid(), Type = DeviceType.Light, Protocol = DeviceProtocol.Zigbee };

        var households = new Mock<IHouseholdRepository>();
        households
            .Setup(r => r.GetMemberAsync(householdId, userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdMember { HouseholdId = householdId, UserId = userId, Role = HouseholdRole.Member });

        var devices = new Mock<IDeviceRepository>();
        devices
            .Setup(r => r.GetDetailsByHouseholdAsync(householdId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new DeviceDetails { Device = this.device, Model = this.plug },
                new DeviceDetails { Device = new Device { Id = Guid.NewGuid() }, Model = lamp }
            ]);

        // Same order as the DI registration: real drivers first.
        var service = new DeviceService(
            devices.Object,
            households.Object,
            new Mock<IRoomRepository>().Object,
            [this.protocol, new SimulatedDeviceProtocol(TimeProvider.System)]);

        List<DeviceWithState> result = await service.GetDevicesAsync(userId, householdId);

        // The MQTT plug never published: offline. The Zigbee lamp is simulated: online.
        Assert.Equal(DeviceStatus.Offline, result[0].State.Status);
        Assert.Equal(DeviceStatus.Online, result[1].State.Status);
    }

    //
    //  Helpers
    //

    private static MqttDeviceProtocol CreateProtocol(bool enabled)
    {
        return new MqttDeviceProtocol(
            Options.Create(new MqttConfig { Enabled = enabled, TopicPrefix = "alfred" }),
            NullLogger<MqttDeviceProtocol>.Instance);
    }
}
