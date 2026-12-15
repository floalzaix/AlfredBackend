/**
 * Persistence contract for the device catalog (APP-01) and the
 * devices connected to a household (APP-02 to APP-06).
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.DAL.Interfaces;

//
//  Interface
//

public interface IDeviceRepository
{
    Task<List<DeviceDetails>> GetSensorDetailsAsync(CancellationToken cancellationToken = default);
    Task SaveSensorReadingsAsync(Guid deviceId, IReadOnlyList<DeviceReading> readings,
        CancellationToken cancellationToken = default);
    Task<List<DeviceReading>> GetSensorReadingsAsync(Guid deviceId, DateTime from, DateTime to,
        CancellationToken cancellationToken = default);
    Task<List<DeviceReading>> GetLatestSensorReadingsAsync(Guid deviceId,
        CancellationToken cancellationToken = default);

    Task<List<CompatibleDevice>> GetManagedCatalogAsync(CancellationToken cancellationToken);
    Task AddCatalogEntryAsync(CompatibleDevice entry, CancellationToken cancellationToken);
    Task UpdateCatalogEntryAsync(CompatibleDevice entry, CancellationToken cancellationToken);

    Task<List<CompatibleDevice>> GetActiveCatalogAsync(
        CancellationToken cancellationToken = default);

    Task<CompatibleDevice?> GetCatalogEntryAsync(
        Guid compatibleDeviceId,
        CancellationToken cancellationToken = default);

    Task<List<DeviceDetails>> GetDetailsByHouseholdAsync(
        Guid householdId,
        CancellationToken cancellationToken = default);

    // PIE-04: devices placed in one room of the household.
    Task<List<DeviceDetails>> GetDetailsByRoomAsync(
        Guid householdId,
        Guid roomId,
        CancellationToken cancellationToken = default);

    /// <summary>Scoped to the household: another household's id gives null.</summary>
    Task<DeviceDetails?> GetDetailsAsync(
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken = default);

    /// <summary>Case-insensitive, excluding the device being renamed.</summary>
    Task<bool> ExistsByNameAsync(
        Guid householdId,
        string name,
        Guid? excludedDeviceId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(Device device, CancellationToken cancellationToken = default);

    Task UpdateAsync(Device device, CancellationToken cancellationToken = default);

    Task DeleteAsync(Device device, CancellationToken cancellationToken = default);
}
