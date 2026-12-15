/** CAP-01/02: membership, bounded historical series, and offline timestamp preservation. */
namespace Backend.Tests.Unit.Services;

using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Moq;

public class SensorHistoryServiceTests
{
    [Theory]
    [InlineData("24h", 24)]
    [InlineData("7d", 168)]
    public async Task History_ShouldRequestExactUtcPeriodAndKeepLatestPointPerBucket(string period, int hours)
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var device = new Device { Id = Guid.NewGuid(), HouseholdId = Guid.NewGuid() };
        var repository = new Mock<IDeviceRepository>();
        var households = new Mock<IHouseholdRepository>();
        var user = Guid.NewGuid();
        households.Setup(r => r.GetMemberAsync(device.HouseholdId, user, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdMember { Role = HouseholdRole.Member });
        repository.Setup(r => r.GetDetailsAsync(device.HouseholdId, device.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeviceDetails { Device = device, Model = new CompatibleDevice { Type = DeviceType.Sensor } });
        using var cancellation = new CancellationTokenSource();
        repository.Setup(r => r.GetSensorReadingsAsync(device.Id, now.UtcDateTime.AddHours(-hours), now.UtcDateTime, cancellation.Token))
            .ReturnsAsync([
                new("temperature", "20", "°C", now.UtcDateTime.AddHours(-1)),
                new("temperature", "21", "°C", now.UtcDateTime.AddHours(-1).AddSeconds(30)),
                new("humidity", "45", "%", now.UtcDateTime.AddHours(-1))]);
        var service = new DeviceService(repository.Object, households.Object, Mock.Of<IRoomRepository>(), [], new FixedClock(now));
        var result = await service.GetSensorHistoryAsync(user, device.HouseholdId, device.Id, period, cancellation.Token);
        Assert.Equal(now.UtcDateTime.AddHours(-hours), result.From);
        Assert.Equal(2, result.Readings.Count);
        Assert.Equal("21", Assert.Single(result.Readings, r => r.Key == "temperature").Value);
        repository.VerifyAll();
    }

    [Fact]
    public async Task OfflineSensor_ShouldRetainLastMeasurementAndItsOriginalTime()
    {
        var timestamp = DateTime.UtcNow.AddDays(-1);
        var device = new DeviceDetails { Device = new Device { Id = Guid.NewGuid() }, Model = new CompatibleDevice { Type = DeviceType.Sensor } };
        var repository = new Mock<IDeviceRepository>();
        repository.Setup(r => r.GetDetailsByHouseholdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([device]);
        repository.Setup(r => r.GetLatestSensorReadingsAsync(device.Device.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new("temperature", "19", "°C", timestamp)]);
        var households = new Mock<IHouseholdRepository>();
        households.Setup(r => r.GetMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdMember());
        var protocol = new Mock<IDeviceProtocol>();
        protocol.Setup(p => p.Supports(It.IsAny<DeviceProtocol>())).Returns(true);
        protocol.Setup(p => p.GetStateAsync(device.Device, device.Model, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeviceState(DeviceStatus.Offline, []));
        var service = new DeviceService(repository.Object, households.Object, Mock.Of<IRoomRepository>(), [protocol.Object]);
        var state = Assert.Single(await service.GetDevicesAsync(Guid.NewGuid(), Guid.NewGuid()));
        Assert.Equal(DeviceStatus.Offline, state.State.Status);
        Assert.Equal(timestamp, Assert.Single(state.State.Readings).MeasuredAt);
    }

    [Fact]
    public async Task History_WhenNotMember_ShouldNotReadMeasurements()
    {
        var repository = new Mock<IDeviceRepository>(MockBehavior.Strict);
        var service = new DeviceService(repository.Object, Mock.Of<IHouseholdRepository>(), Mock.Of<IRoomRepository>(), []);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetSensorHistoryAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "24h"));
        repository.VerifyNoOtherCalls();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
