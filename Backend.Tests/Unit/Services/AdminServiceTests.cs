/**
 * Unit tests for AdminService (SUP-02 to SUP-04) and the suspended
 * login refusal (SUP-03, AuthService).
 */

//
//  Imports
//

namespace Backend.Tests.Unit.Services;

using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

//
//  Class
//

public class AdminServiceTests
{
    //
    //  Properties
    //

    private readonly Mock<ISupervisionRepository> repository = new();
    private readonly Mock<IDeviceRepository> devices = new();
    private readonly Mock<IDeviceService> deviceService = new();
    private readonly Mock<ISupervisionLogger> supervision = new();
    private readonly Guid adminId = Guid.NewGuid();

    private AdminService Service => new(
        this.repository.Object,
        this.devices.Object,
        this.deviceService.Object,
        this.supervision.Object,
        TimeProvider.System);

    //
    //  Methods — SUP-03
    //

    [Fact]
    public async Task Suspend_OwnAccount_ShouldThrowConflict()
    {
        this.SetupUser(this.adminId, "Admin");

        await Assert.ThrowsAsync<ConflictException>(() =>
            this.Service.SetSuspensionAsync(this.adminId, this.adminId, true, null));
        this.VerifyNotSaved();
    }

    [Fact]
    public async Task Suspend_AnotherPlatformAdmin_ShouldThrowConflict()
    {
        Guid otherAdmin = Guid.NewGuid();
        this.SetupUser(otherAdmin, "Admin");

        await Assert.ThrowsAsync<ConflictException>(() =>
            this.Service.SetSuspensionAsync(this.adminId, otherAdmin, true, null));
        this.VerifyNotSaved();
    }

    [Fact]
    public async Task Suspend_User_ShouldSaveReasonAndLog()
    {
        Guid userId = Guid.NewGuid();
        User user = this.SetupUser(userId, "User");

        await this.Service.SetSuspensionAsync(this.adminId, userId, true, "  Spam  ");

        Assert.True(user.IsSuspended);
        Assert.NotNull(user.SuspendedAt);
        Assert.Equal("Spam", user.SuspensionReason);
        this.repository.Verify(r => r.SetSuspensionAsync(user, It.IsAny<CancellationToken>()), Times.Once);
        this.supervision.Verify(s => s.LogAsync(
            SupervisionLogType.Account, SupervisionLogLevel.Warning, It.Is<string>(m => m.Contains("Spam")),
            userId, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reactivate_ShouldClearTheSuspension()
    {
        Guid userId = Guid.NewGuid();
        User user = this.SetupUser(userId, "User");
        user.IsSuspended = true;
        user.SuspendedAt = DateTime.UtcNow;
        user.SuspensionReason = "Spam";

        await this.Service.SetSuspensionAsync(this.adminId, userId, false, null);

        Assert.False(user.IsSuspended);
        Assert.Null(user.SuspendedAt);
        Assert.Null(user.SuspensionReason);
    }

    [Fact]
    public async Task Suspend_AlreadySuspended_ShouldChangeNothing()
    {
        Guid userId = Guid.NewGuid();
        User user = this.SetupUser(userId, "User");
        user.IsSuspended = true;

        await this.Service.SetSuspensionAsync(this.adminId, userId, true, "Autre motif");

        this.VerifyNotSaved();
    }

    //
    //  Methods — SUP-02 / SUP-04
    //

    [Fact]
    public async Task GetHousehold_ShouldOnlyReadDeviceStates()
    {
        Guid householdId = Guid.NewGuid();
        this.repository
            .Setup(r => r.GetHouseholdOverviewAsync(householdId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdOverview(householdId, "Maison", DateTime.UtcNow, 1, ["alice"], 1));
        this.repository
            .Setup(r => r.GetHouseholdMembersAsync(householdId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var lamp = new DeviceDetails { Device = new Device { Id = Guid.NewGuid(), Name = "Lampe" } };
        this.devices
            .Setup(r => r.GetDetailsByHouseholdAsync(householdId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([lamp]);
        this.deviceService
            .Setup(s => s.ReadStateAsync(lamp, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeviceState(DeviceStatus.Offline, []));

        HouseholdMaintenanceView view = await this.Service.GetHouseholdAsync(householdId);

        Assert.Equal(DeviceStatus.Offline, Assert.Single(view.Devices).State.Status);
        this.deviceService.Verify(
            s => s.ApplyCommandAsync(It.IsAny<DeviceDetails>(), It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetLogs_WithFromAfterTo_ShouldThrowBadRequest()
    {
        var filter = new SupervisionLogFilter(DateTime.UtcNow, DateTime.UtcNow.AddDays(-1), null, null, 100);

        await Assert.ThrowsAsync<BadRequestException>(() => this.Service.GetLogsAsync(filter));
    }

    [Fact]
    public async Task GetLogs_ShouldCapTheLimit()
    {
        this.repository
            .Setup(r => r.GetLogsAsync(It.IsAny<SupervisionLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await this.Service.GetLogsAsync(new SupervisionLogFilter(null, null, SupervisionLogType.Security, null, 10_000));

        this.repository.Verify(r => r.GetLogsAsync(
            It.Is<SupervisionLogFilter>(f => f.Limit == AdminService.MaxLogs && f.Type == SupervisionLogType.Security),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SupervisionLogger_WhenStorageFails_ShouldNotThrow()
    {
        this.repository
            .Setup(r => r.AddLogAsync(It.IsAny<SupervisionLog>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database down"));
        var logger = new SupervisionLogger(
            this.repository.Object, TimeProvider.System, NullLogger<SupervisionLogger>.Instance);

        await logger.LogAsync(SupervisionLogType.System, SupervisionLogLevel.Error, "boom");
    }

    //
    //  Helpers
    //

    private User SetupUser(Guid id, string role)
    {
        var user = new User { Id = id, Username = $"user-{role}", Email = $"{id}@example.com", Role = role };
        this.repository.Setup(r => r.GetUserAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        this.repository
            .Setup(r => r.GetUserOverviewsAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [new UserOverview(id, user.Username, user.Email, role, user.IsSuspended,
                user.SuspendedAt, user.SuspensionReason, 0)]);
        return user;
    }

    private void VerifyNotSaved()
    {
        this.repository.Verify(r => r.SetSuspensionAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
