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

    Task DeleteDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken = default);
}
