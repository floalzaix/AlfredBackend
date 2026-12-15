/** Notification episode boundaries, combined conditions and household permissions. */
using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace Backend.Tests.Unit.Services;

public class NotificationServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
    private static DeviceWithState Observation(DeviceStatus status = DeviceStatus.Online, string? window = "on") => new(
        new DeviceDetails
        {
            Device = new Device { Id = Guid.NewGuid(), HouseholdId = Guid.NewGuid(), Name = "Fenêtre" },
            Model = new CompatibleDevice { Type = DeviceType.Sensor }
        },
        new DeviceState(status, window is null ? [] : [new DeviceReading("windowopen", window)]));

    [Fact]
    public void Offline_OneEventPerEpisode_RearmsOnlyAfterOnline()
    {
        var state = new NotificationState();
        var offline = Observation(DeviceStatus.Offline);
        Assert.Equal("offline", Assert.Single(NotificationService.Evaluate(offline, state, false, Now)).Kind);
        Assert.Empty(NotificationService.Evaluate(offline, state, false, Now.AddMinutes(1)));
        NotificationService.Evaluate(offline with { State = new(DeviceStatus.Online, []) }, state, false, Now.AddMinutes(2));
        Assert.Single(NotificationService.Evaluate(offline, state, false, Now.AddMinutes(3)));
    }

    [Fact]
    public void Window_OnlyAfterTenMinutes_OnceUntilClosed_UnknownResetsTimer()
    {
        var state = new NotificationState();
        var open = Observation();
        Assert.Empty(NotificationService.Evaluate(open, state, false, Now));
        Assert.Empty(NotificationService.Evaluate(open, state, false, Now.AddMinutes(10)));
        Assert.Equal("window-open", Assert.Single(NotificationService.Evaluate(open, state, false, Now.AddMinutes(10).AddSeconds(1))).Kind);
        Assert.Empty(NotificationService.Evaluate(open, state, false, Now.AddMinutes(15)));
        NotificationService.Evaluate(Observation(window: null), state, false, Now.AddMinutes(16));
        Assert.Empty(NotificationService.Evaluate(open, state, false, Now.AddMinutes(17)));
        Assert.Single(NotificationService.Evaluate(open, state, false, Now.AddMinutes(28)));
    }

    [Fact]
    public void CombinedCondition_SuppressesGenericDuplicate_AndRearms()
    {
        var state = new NotificationState();
        var open = Observation();
        Assert.Equal("window-heating", Assert.Single(NotificationService.Evaluate(open, state, true, Now)).Kind);
        Assert.Empty(NotificationService.Evaluate(open, state, true, Now.AddMinutes(11)));
        Assert.Empty(NotificationService.Evaluate(open, state, null, Now.AddMinutes(11).AddSeconds(10)));
        Assert.Empty(NotificationService.Evaluate(open, state, true, Now.AddMinutes(11).AddSeconds(20)));
        Assert.Empty(NotificationService.Evaluate(open, state, false, Now.AddMinutes(12)));
        Assert.Single(NotificationService.Evaluate(open, state, true, Now.AddMinutes(13)));
        NotificationService.Evaluate(Observation(window: "off"), state, true, Now.AddMinutes(14));
        Assert.Null(state.WindowOpenedAt);
        Assert.Single(NotificationService.Evaluate(open, state, true, Now.AddMinutes(15)));
    }

    [Fact]
    public async Task Journal_RequiresHouseholdAdmin_NotGlobalRole()
    {
        var repository = new Mock<INotificationRepository>();
        var households = new Mock<IHouseholdRepository>();
        var user = Guid.NewGuid(); var home = Guid.NewGuid();
        var service = new NotificationService(repository.Object, households.Object, [], TimeProvider.System, NullLogger<NotificationService>.Instance);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetActivityAsync(user, home, 0, default));
        households.Setup(h => h.GetMemberAsync(home, user, It.IsAny<CancellationToken>())).ReturnsAsync(new HouseholdMember { Role = HouseholdRole.Member });
        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetActivityAsync(user, home, 0, default));
        repository.Verify(r => r.GetActivityAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public async Task CombinedCondition_RequiresSameHouseholdAndRoom(bool sameHousehold, bool sameRoom, bool expected)
    {
        var repository = new Mock<INotificationRepository>();
        var protocol = new Mock<IDeviceProtocol>();
        var window = Observation().Details;
        window.Device.RoomId = Guid.NewGuid();
        var thermostat = new DeviceDetails
        {
            Device = new Device
            {
                Id = Guid.NewGuid(),
                HouseholdId = sameHousehold ? window.Device.HouseholdId : Guid.NewGuid(),
                RoomId = sameRoom ? window.Device.RoomId : Guid.NewGuid()
            },
            Model = new CompatibleDevice { Type = DeviceType.Thermostat }
        };
        repository.Setup(r => r.GetDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([window, thermostat]);
        protocol.Setup(p => p.Supports(It.IsAny<DeviceProtocol>())).Returns(true);
        protocol.Setup(p => p.GetStateAsync(window.Device, window.Model, It.IsAny<CancellationToken>())).ReturnsAsync(new DeviceState(DeviceStatus.Online, [new("windowOpen", "true")]));
        protocol.Setup(p => p.GetStateAsync(thermostat.Device, thermostat.Model, It.IsAny<CancellationToken>())).ReturnsAsync(new DeviceState(DeviceStatus.Online, [new("heating", "on")]));
        var events = new List<HouseholdNotification>();
        repository.Setup(r => r.SaveAsync(It.IsAny<NotificationState>(), It.IsAny<Guid?>(), It.IsAny<IReadOnlyList<HouseholdNotification>>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationState, Guid?, IReadOnlyList<HouseholdNotification>, CancellationToken>((_, _, added, _) => events.AddRange(added)).ReturnsAsync(true);
        var service = new NotificationService(repository.Object, Mock.Of<IHouseholdRepository>(), [protocol.Object], TimeProvider.System, NullLogger<NotificationService>.Instance);
        await service.EvaluateAsync(default);
        Assert.Equal(expected ? 1 : 0, events.Count);
    }
}
