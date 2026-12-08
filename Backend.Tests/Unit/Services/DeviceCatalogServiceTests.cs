/**
 * SUP-01 business rules. HTTP authorization is covered by integration tests.
 */
namespace Backend.Tests.Unit.Services;

using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Moq;

public class DeviceCatalogServiceTests
{
    private readonly Mock<IDeviceRepository> _repository = new();
    private readonly DeviceService _service;

    public DeviceCatalogServiceTests()
    {
        _service = new(_repository.Object, Mock.Of<IHouseholdRepository>(),
            Mock.Of<IRoomRepository>(), Array.Empty<IDeviceProtocol>());
    }

    [Fact]
    public async Task Create_TrimsMetadataAndStartsActive()
    {
        using var cancellation = new CancellationTokenSource();
        CompatibleDevice entry = await _service.CreateCatalogEntryAsync(
            " Lamp ", " Maker ", DeviceType.Light, DeviceProtocol.Zigbee, true, cancellation.Token);

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal("Lamp", entry.Name);
        Assert.Equal("Maker", entry.Manufacturer);
        Assert.Equal(DeviceType.Light, entry.Type);
        Assert.Equal(DeviceProtocol.Zigbee, entry.Protocol);
        Assert.True(entry.IsActive);
        Assert.True(entry.SupportsColor);
        _repository.Verify(r => r.AddCatalogEntryAsync(entry, cancellation.Token), Times.Once);
    }

    [Fact]
    public async Task Update_PreservesInactiveStatusAndId()
    {
        var entry = new CompatibleDevice { Id = Guid.NewGuid(), IsActive = false };
        using var cancellation = new CancellationTokenSource();
        _repository.Setup(r => r.GetCatalogEntryAsync(entry.Id, cancellation.Token)).ReturnsAsync(entry);

        var result = await _service.UpdateCatalogEntryAsync(
            entry.Id, " New name ", " Maker ", DeviceType.Sensor, DeviceProtocol.Matter,
            true, cancellation.Token);

        Assert.Equal(entry.Id, result.Id);
        Assert.Equal("New name", result.Name);
        Assert.Equal("Maker", result.Manufacturer);
        Assert.Equal(DeviceType.Sensor, result.Type);
        Assert.Equal(DeviceProtocol.Matter, result.Protocol);
        // Only lights can change color, whatever the request says.
        Assert.False(result.SupportsColor);
        Assert.False(result.IsActive);
        _repository.Verify(r => r.UpdateCatalogEntryAsync(entry, cancellation.Token), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetStatus_PreservesMetadataAndPropagatesCancellation(bool isActive)
    {
        var entry = new CompatibleDevice
        {
            Id = Guid.NewGuid(),
            Name = "Lamp",
            Manufacturer = "Maker",
            Type = DeviceType.Light,
            Protocol = DeviceProtocol.Zigbee
        };
        using var cancellation = new CancellationTokenSource();
        _repository.Setup(r => r.GetCatalogEntryAsync(entry.Id, cancellation.Token)).ReturnsAsync(entry);

        var result = await _service.SetCatalogEntryStatusAsync(entry.Id, isActive, cancellation.Token);

        Assert.Equal(isActive, result.IsActive);
        Assert.Equal("Lamp", result.Name);
        Assert.Equal("Maker", result.Manufacturer);
        Assert.Equal(DeviceType.Light, result.Type);
        Assert.Equal(DeviceProtocol.Zigbee, result.Protocol);
        _repository.Verify(r => r.UpdateCatalogEntryAsync(entry, cancellation.Token), Times.Once);
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Device>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task MissingEntry_ThrowsNotFoundAndDoesNotSave()
    {
        var id = Guid.NewGuid();
        var error = await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.UpdateCatalogEntryAsync(id, "Lamp", "Maker", DeviceType.Light,
                DeviceProtocol.Zigbee, false, CancellationToken.None));
        Assert.Equal("Appareil introuvable dans le catalogue.", error.Message);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.SetCatalogEntryStatusAsync(id, false, CancellationToken.None));
        _repository.Verify(r => r.UpdateCatalogEntryAsync(
            It.IsAny<CompatibleDevice>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ManagedCatalog_IncludesInactiveEntries()
    {
        var entries = new List<CompatibleDevice> { new() { IsActive = false } };
        using var cancellation = new CancellationTokenSource();
        _repository.Setup(r => r.GetManagedCatalogAsync(cancellation.Token)).ReturnsAsync(entries);

        var result = await _service.GetManagedCatalogAsync(cancellation.Token);

        Assert.Same(entries, result);
        _repository.Verify(r => r.GetManagedCatalogAsync(cancellation.Token), Times.Once);
    }
}
