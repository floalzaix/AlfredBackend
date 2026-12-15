/**
 * Unit tests for DeviceService (APP-02 to APP-06, PIE-03/04/06,
 * CTL-01 to CTL-04).
 *
 * Repositories and the protocol layer are mocked: these tests
 * check access rules, validation and the protocol calls.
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

using Moq;

//
//  Class
//

public class DeviceServiceTests
{
    //
    //  Properties
    //

    private readonly Mock<IDeviceRepository> deviceRepository = new();
    private readonly Mock<IHouseholdRepository> householdRepository = new();
    private readonly Mock<IRoomRepository> roomRepository = new();
    private readonly Mock<IDeviceProtocol> protocol = new();
    private readonly DeviceService deviceService;

    private readonly Guid householdId = Guid.NewGuid();
    private readonly Guid userId = Guid.NewGuid();

    private static readonly DeviceState OnlineState = new(DeviceStatus.Online, []);

    private readonly CompatibleDevice lamp = new()
    {
        Id = Guid.NewGuid(),
        Name = "Ampoule",
        Manufacturer = "Lumina",
        Type = DeviceType.Light,
        Protocol = DeviceProtocol.Zigbee,
        IsActive = true
    };

    //
    //  Constructor
    //

    public DeviceServiceTests()
    {
        this.protocol.Setup(p => p.Supports(It.IsAny<DeviceProtocol>())).Returns(true);
        this.protocol
            .Setup(p => p.ConnectAsync(It.IsAny<Device>(), It.IsAny<CompatibleDevice>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(OnlineState);
        this.protocol
            .Setup(p => p.GetStateAsync(It.IsAny<Device>(), It.IsAny<CompatibleDevice>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(OnlineState);
        this.deviceRepository
            .Setup(r => r.GetCatalogEntryAsync(this.lamp.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(this.lamp);

        this.deviceService = new DeviceService(
            this.deviceRepository.Object,
            this.householdRepository.Object,
            this.roomRepository.Object,
            [this.protocol.Object]);
    }

    //
    //  Methods — APP-02
    //

    [Fact]
    public async Task ConnectDevice_WhenCallerIsMember_ShouldThrowForbidden()
    {
        this.SetupRole(HouseholdRole.Member);

        await Assert.ThrowsAsync<ForbiddenException>(() => this.ConnectAsync("Lampe"));

        this.VerifyNothingSaved();
    }

    [Fact]
    public async Task ConnectDevice_WhenCallerIsNotMember_ShouldThrowNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => this.ConnectAsync("Lampe"));

        this.VerifyNothingSaved();
    }

    [Fact]
    public async Task ConnectDevice_WhenNameTaken_ShouldThrowConflict()
    {
        this.SetupRole(HouseholdRole.Admin);
        this.deviceRepository
            .Setup(r => r.ExistsByNameAsync(this.householdId, "Lampe", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await Assert.ThrowsAsync<ConflictException>(() => this.ConnectAsync(" Lampe "));

        this.VerifyNothingSaved();
    }

    [Fact]
    public async Task ConnectDevice_WhenRoomFromAnotherHousehold_ShouldThrowNotFound()
    {
        this.SetupRole(HouseholdRole.Admin);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            this.ConnectAsync("Lampe", roomId: Guid.NewGuid()));

        this.VerifyNothingSaved();
    }

    [Fact]
    public async Task ConnectDevice_WhenCatalogEntryInactive_ShouldThrowConflict()
    {
        this.SetupRole(HouseholdRole.Admin);
        this.lamp.IsActive = false;

        await Assert.ThrowsAsync<ConflictException>(() => this.ConnectAsync("Lampe"));

        this.VerifyNothingSaved();
    }

    [Fact]
    public async Task ConnectDevice_AsAdmin_ShouldPairThenSaveWithState()
    {
        this.SetupRole(HouseholdRole.Admin);

        DeviceWithState result = await this.ConnectAsync("  Lampe  ", "  ");

        Assert.Equal("Lampe", result.Details.Device.Name);
        Assert.Null(result.Details.Device.Description);
        Assert.Equal(this.householdId, result.Details.Device.HouseholdId);
        Assert.Equal(DeviceStatus.Online, result.State.Status);
        this.protocol.Verify(
            p => p.ConnectAsync(It.IsAny<Device>(), this.lamp, It.IsAny<CancellationToken>()),
            Times.Once);
        this.deviceRepository.Verify(
            r => r.AddAsync(It.IsAny<Device>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    //
    //  Methods — APP-03
    //

    [Fact]
    public async Task GetDevices_AsMember_ShouldReturnDevicesWithProtocolState()
    {
        this.SetupRole(HouseholdRole.Member);
        DeviceDetails details = this.Details("Lampe");
        this.deviceRepository
            .Setup(r => r.GetDetailsByHouseholdAsync(this.householdId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([details]);

        List<DeviceWithState> devices = await this.deviceService.GetDevicesAsync(
            this.userId,
            this.householdId);

        DeviceWithState device = Assert.Single(devices);
        Assert.Same(details, device.Details);
        Assert.Same(OnlineState, device.State);
    }

    //
    //  Methods — APP-05 / APP-06
    //

    [Fact]
    public async Task UpdateDevice_WhenCallerIsMember_ShouldThrowForbidden()
    {
        this.SetupRole(HouseholdRole.Member);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            this.deviceService.UpdateDeviceAsync(
                this.userId, this.householdId, Guid.NewGuid(), "Lampe", null, null));

        this.deviceRepository.Verify(
            r => r.UpdateAsync(It.IsAny<Device>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateDevice_AsAdmin_ShouldSaveNameDescriptionAndRoom()
    {
        this.SetupRole(HouseholdRole.Admin);
        DeviceDetails details = this.SetupDevice("Lampe");
        var room = new Room { Id = Guid.NewGuid(), HouseholdId = this.householdId, Name = "Salon" };
        this.roomRepository
            .Setup(r => r.GetByIdAsync(this.householdId, room.Id))
            .ReturnsAsync(room);

        DeviceWithState result = await this.deviceService.UpdateDeviceAsync(
            this.userId, this.householdId, details.Device.Id, "Lampe du salon", " Au plafond ", room.Id);

        Assert.Equal("Lampe du salon", result.Details.Device.Name);
        Assert.Equal("Au plafond", result.Details.Device.Description);
        Assert.Equal(room.Id, result.Details.Device.RoomId);
        Assert.Equal("Salon", result.Details.RoomName);
        this.deviceRepository.Verify(
            r => r.UpdateAsync(details.Device, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeleteDevice_WhenDeviceInAnotherHousehold_ShouldThrowNotFound()
    {
        this.SetupRole(HouseholdRole.Admin);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            this.deviceService.DeleteDeviceAsync(this.userId, this.householdId, Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteDevice_AsAdmin_ShouldDisconnectThenDelete()
    {
        this.SetupRole(HouseholdRole.Admin);
        DeviceDetails details = this.SetupDevice("Lampe");

        await this.deviceService.DeleteDeviceAsync(this.userId, this.householdId, details.Device.Id);

        this.protocol.Verify(
            p => p.DisconnectAsync(details.Device, It.IsAny<CancellationToken>()),
            Times.Once);
        this.deviceRepository.Verify(
            r => r.DeleteAsync(details.Device, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    //
    //  Methods — PIE-03 / PIE-04 / PIE-06
    //

    [Fact]
    public async Task MoveDevice_WhenCallerIsMember_ShouldThrowForbidden()
    {
        this.SetupRole(HouseholdRole.Member);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            this.deviceService.MoveDeviceAsync(this.userId, this.householdId, Guid.NewGuid(), null));

        this.VerifyNeverUpdated();
    }

    [Fact]
    public async Task MoveDevice_WhenDeviceNotConnectedToHousehold_ShouldThrowNotFound()
    {
        this.SetupRole(HouseholdRole.Admin);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            this.deviceService.MoveDeviceAsync(this.userId, this.householdId, Guid.NewGuid(), null));

        this.VerifyNeverUpdated();
    }

    [Fact]
    public async Task MoveDevice_WhenRoomFromAnotherHousehold_ShouldThrowNotFound()
    {
        this.SetupRole(HouseholdRole.Admin);
        DeviceDetails details = this.SetupDevice("Lampe");

        await Assert.ThrowsAsync<NotFoundException>(() =>
            this.deviceService.MoveDeviceAsync(
                this.userId, this.householdId, details.Device.Id, Guid.NewGuid()));

        this.VerifyNeverUpdated();
    }

    [Fact]
    public async Task MoveDevice_ToAnotherRoom_ShouldKeepIdAndNotRepair()
    {
        this.SetupRole(HouseholdRole.Admin);
        DeviceDetails details = this.SetupDevice("Lampe");
        Guid deviceId = details.Device.Id;
        details.Device.RoomId = Guid.NewGuid();
        Room kitchen = this.SetupRoom("Cuisine");

        DeviceWithState result = await this.deviceService.MoveDeviceAsync(
            this.userId, this.householdId, deviceId, kitchen.Id);

        Assert.Equal(deviceId, result.Details.Device.Id);
        Assert.Equal(kitchen.Id, result.Details.Device.RoomId);
        Assert.Equal("Cuisine", result.Details.RoomName);
        this.deviceRepository.Verify(
            r => r.UpdateAsync(details.Device, It.IsAny<CancellationToken>()),
            Times.Once);
        this.protocol.Verify(
            p => p.ConnectAsync(It.IsAny<Device>(), It.IsAny<CompatibleDevice>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task MoveDevice_WithNullRoom_ShouldTakeDeviceOutOfItsRoom()
    {
        this.SetupRole(HouseholdRole.Admin);
        DeviceDetails details = this.SetupDevice("Lampe");
        details.Device.RoomId = Guid.NewGuid();
        details.RoomName = "Salon";

        DeviceWithState result = await this.deviceService.MoveDeviceAsync(
            this.userId, this.householdId, details.Device.Id, null);

        Assert.Null(result.Details.Device.RoomId);
        Assert.Null(result.Details.RoomName);
        this.deviceRepository.Verify(
            r => r.UpdateAsync(details.Device, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetRoomDevices_WhenRoomUnknown_ShouldThrowNotFound()
    {
        this.SetupRole(HouseholdRole.Member);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            this.deviceService.GetRoomDevicesAsync(this.userId, this.householdId, Guid.NewGuid()));
    }

    [Fact]
    public async Task GetRoomDevices_AsMember_ShouldReturnRoomDevicesWithState()
    {
        this.SetupRole(HouseholdRole.Member);
        Room room = this.SetupRoom("Salon");
        DeviceDetails details = this.Details("Lampe");
        this.deviceRepository
            .Setup(r => r.GetDetailsByRoomAsync(this.householdId, room.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([details]);

        List<DeviceWithState> devices = await this.deviceService.GetRoomDevicesAsync(
            this.userId, this.householdId, room.Id);

        DeviceWithState device = Assert.Single(devices);
        Assert.Same(OnlineState, device.State);
    }

    //
    //  Methods — CTL-01 to CTL-04
    //

    [Fact]
    public async Task SendCommand_WhenCallerIsNotMember_ShouldThrowForbidden()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            this.deviceService.SendCommandAsync(
                this.userId, this.householdId, Guid.NewGuid(), new DeviceCommand(Power: true)));

        this.VerifyNoCommandSent();
    }

    [Fact]
    public async Task SendCommand_AsMember_ShouldSendAndReturnNewState()
    {
        this.SetupRole(HouseholdRole.Member);
        DeviceDetails details = this.SetupDevice("Lampe");
        var command = new DeviceCommand(Power: false);
        var newState = new DeviceState(DeviceStatus.Online, [new DeviceReading("power", "off")]);
        this.protocol
            .Setup(p => p.SendCommandAsync(details.Device, this.lamp, command, It.IsAny<CancellationToken>()))
            .ReturnsAsync(newState);

        DeviceWithState result = await this.deviceService.SendCommandAsync(
            this.userId, this.householdId, details.Device.Id, command);

        Assert.Same(newState, result.State);
    }

    [Fact]
    public async Task SendCommand_WhenDeviceOffline_ShouldThrowConflictWithClearMessage()
    {
        this.SetupRole(HouseholdRole.Member);
        DeviceDetails details = this.SetupDevice("Lampe du salon");
        this.protocol
            .Setup(p => p.GetStateAsync(details.Device, this.lamp, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeviceState(DeviceStatus.Offline, []));

        ConflictException ex = await Assert.ThrowsAsync<ConflictException>(() =>
            this.deviceService.SendCommandAsync(
                this.userId, this.householdId, details.Device.Id, new DeviceCommand(Power: true)));

        Assert.Contains("Lampe du salon", ex.Message);
        Assert.Contains("hors ligne", ex.Message);
        this.VerifyNoCommandSent();
    }

    [Theory]
    [InlineData(DeviceType.Shutter, false, true, null, null, null)]
    [InlineData(DeviceType.Sensor, false, null, 50, null, null)]
    [InlineData(DeviceType.Light, false, null, null, "#FF0000", null)]
    [InlineData(DeviceType.Light, false, null, null, null, 40)]
    [InlineData(DeviceType.Light, false, null, null, null, null)]
    public async Task SendCommand_WhenNotSupportedByDevice_ShouldThrowBadRequest(
        DeviceType type,
        bool supportsColor,
        bool? power,
        int? brightness,
        string? color,
        int? position)
    {
        this.SetupRole(HouseholdRole.Member);
        this.lamp.Type = type;
        this.lamp.SupportsColor = supportsColor;
        DeviceDetails details = this.SetupDevice("Appareil");

        await Assert.ThrowsAsync<BadRequestException>(() =>
            this.deviceService.SendCommandAsync(
                this.userId,
                this.householdId,
                details.Device.Id,
                new DeviceCommand(power, brightness, color, position)));

        this.VerifyNoCommandSent();
    }

    [Fact]
    public async Task GetDevice_AsMember_ShouldReturnLiveState()
    {
        this.SetupRole(HouseholdRole.Member);
        DeviceDetails details = this.SetupDevice("Lampe");

        DeviceWithState result = await this.deviceService.GetDeviceAsync(
            this.userId, this.householdId, details.Device.Id);

        Assert.Same(OnlineState, result.State);
    }

    //
    //  Helpers
    //

    private Task<DeviceWithState> ConnectAsync(
        string name,
        string? description = null,
        Guid? roomId = null)
    {
        return this.deviceService.ConnectDeviceAsync(
            this.userId, this.householdId, this.lamp.Id, name, description, roomId);
    }

    private void SetupRole(HouseholdRole role)
    {
        this.householdRepository
            .Setup(r => r.GetMemberAsync(this.householdId, this.userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdMember
            {
                HouseholdId = this.householdId,
                UserId = this.userId,
                Role = role,
                JoinedAt = DateTime.UtcNow
            });
    }

    private DeviceDetails Details(string name)
    {
        return new DeviceDetails
        {
            Device = new Device
            {
                Id = Guid.NewGuid(),
                HouseholdId = this.householdId,
                CompatibleDeviceId = this.lamp.Id,
                Name = name,
                CreatedAt = DateTime.UtcNow
            },
            Model = this.lamp
        };
    }

    private DeviceDetails SetupDevice(string name)
    {
        DeviceDetails details = this.Details(name);
        this.deviceRepository
            .Setup(r => r.GetDetailsAsync(this.householdId, details.Device.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(details);
        return details;
    }

    private Room SetupRoom(string name)
    {
        var room = new Room { Id = Guid.NewGuid(), HouseholdId = this.householdId, Name = name };
        this.roomRepository
            .Setup(r => r.GetByIdAsync(this.householdId, room.Id))
            .ReturnsAsync(room);
        return room;
    }

    private void VerifyNeverUpdated()
    {
        this.deviceRepository.Verify(
            r => r.UpdateAsync(It.IsAny<Device>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private void VerifyNoCommandSent()
    {
        this.protocol.Verify(
            p => p.SendCommandAsync(
                It.IsAny<Device>(),
                It.IsAny<CompatibleDevice>(),
                It.IsAny<DeviceCommand>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private void VerifyNothingSaved()
    {
        this.deviceRepository.Verify(
            r => r.AddAsync(It.IsAny<Device>(), It.IsAny<CancellationToken>()),
            Times.Never);
        this.protocol.Verify(
            p => p.ConnectAsync(It.IsAny<Device>(), It.IsAny<CompatibleDevice>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
