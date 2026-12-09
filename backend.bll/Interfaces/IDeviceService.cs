/**
 * Business contract for the devices (APP-01 to APP-06).
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.BLL.Interfaces;

//
//  Interface
//

public interface IDeviceService
{
    Task<SensorHistory> GetSensorHistoryAsync(Guid userId, Guid householdId, Guid deviceId,
        string period, CancellationToken cancellationToken = default);
    Task CollectSensorReadingsAsync(CancellationToken cancellationToken = default);

    // SUP-01: called only by routes protected with the platform Admin policy.
    Task<List<CompatibleDevice>> GetManagedCatalogAsync(CancellationToken cancellationToken);
    Task<CompatibleDevice> CreateCatalogEntryAsync(
        string name, string manufacturer, DeviceType type, DeviceProtocol protocol,
        bool supportsColor, CancellationToken cancellationToken);
    Task<CompatibleDevice> UpdateCatalogEntryAsync(
        Guid entryId, string name, string manufacturer, DeviceType type, DeviceProtocol protocol,
        bool supportsColor, CancellationToken cancellationToken);
    Task<CompatibleDevice> SetCatalogEntryStatusAsync(
        Guid entryId, bool isActive, CancellationToken cancellationToken);

    Task<List<CompatibleDevice>> GetCatalogAsync(
        CancellationToken cancellationToken = default);

    Task<List<DeviceWithState>> GetDevicesAsync(
        Guid userId,
        Guid householdId,
        CancellationToken cancellationToken = default);

    Task<DeviceWithState> ConnectDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid compatibleDeviceId,
        string name,
        string? description,
        Guid? roomId,
        CancellationToken cancellationToken = default);

    Task<DeviceWithState> UpdateDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        string name,
        string? description,
        Guid? roomId,
        CancellationToken cancellationToken = default);

    // PIE-04
    Task<List<DeviceWithState>> GetRoomDevicesAsync(
        Guid userId,
        Guid householdId,
        Guid roomId,
        CancellationToken cancellationToken = default);

    // PIE-03 / PIE-06: null roomId takes the device out of its room.
    Task<DeviceWithState> MoveDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        Guid? roomId,
        CancellationToken cancellationToken = default);

    // CTL-04
    Task<DeviceWithState> GetDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken = default);

    // CTL-01 to CTL-03
    Task<DeviceWithState> SendCommandAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        DeviceCommand command,
        CancellationToken cancellationToken = default);

    // ROU: command / state for the routines (no user, same device rules).
    Task<DeviceState> ApplyCommandAsync(
        DeviceDetails details,
        DeviceCommand command,
        CancellationToken cancellationToken = default);

    Task<DeviceState> ReadStateAsync(
        DeviceDetails details,
        CancellationToken cancellationToken = default);

    Task DeleteDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken = default);
}
