/**
 * Handles the database interactions for the device catalog and
 * the devices connected to households.
 */

//
//  Imports
//

using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.EntityFrameworkCore;

namespace Backend.DAL.Repositories;

//
//  Class
//

public class DeviceRepository(
    AppDbContext db
) : IDeviceRepository
{
    //
    //  Methods — catalog
    //

    public Task<List<CompatibleDevice>> GetManagedCatalogAsync(CancellationToken cancellationToken)
    {
        return db.CompatibleDevices.AsNoTracking()
            .OrderBy(model => model.Type)
            .ThenBy(model => model.Name)
            .ThenBy(model => model.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddCatalogEntryAsync(CompatibleDevice entry, CancellationToken cancellationToken)
    {
        db.CompatibleDevices.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateCatalogEntryAsync(CompatibleDevice entry, CancellationToken cancellationToken)
    {
        db.CompatibleDevices.Update(entry);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<List<CompatibleDevice>> GetActiveCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        return db.CompatibleDevices
            .AsNoTracking()
            .Where(model => model.IsActive)
            .OrderBy(model => model.Type)
            .ThenBy(model => model.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<CompatibleDevice?> GetCatalogEntryAsync(
        Guid compatibleDeviceId,
        CancellationToken cancellationToken = default)
    {
        return db.CompatibleDevices
            .AsNoTracking()
            .SingleOrDefaultAsync(
                model => model.Id == compatibleDeviceId,
                cancellationToken);
    }

    //
    //  Methods — household devices
    //

    public Task<List<DeviceDetails>> GetDetailsByHouseholdAsync(
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        return this.QueryDetails()
            .Where(details => details.Device.HouseholdId == householdId)
            .OrderBy(details => details.Device.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<List<DeviceDetails>> GetDetailsByRoomAsync(
        Guid householdId,
        Guid roomId,
        CancellationToken cancellationToken = default)
    {
        return this.QueryDetails()
            .Where(details => details.Device.HouseholdId == householdId
                && details.Device.RoomId == roomId)
            .OrderBy(details => details.Device.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<DeviceDetails?> GetDetailsAsync(
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        return this.QueryDetails()
            .SingleOrDefaultAsync(
                details => details.Device.Id == deviceId
                    && details.Device.HouseholdId == householdId,
                cancellationToken);
    }

    public Task<bool> ExistsByNameAsync(
        Guid householdId,
        string name,
        Guid? excludedDeviceId = null,
        CancellationToken cancellationToken = default)
    {
        string lowerName = name.ToLower();

        return db.Devices.AnyAsync(
            device => device.HouseholdId == householdId
                && device.Name.ToLower() == lowerName
                && device.Id != excludedDeviceId,
            cancellationToken);
    }

    public async Task AddAsync(
        Device device,
        CancellationToken cancellationToken = default)
    {
        db.Devices.Add(device);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(
        Device device,
        CancellationToken cancellationToken = default)
    {
        db.Devices.Update(device);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(
        Device device,
        CancellationToken cancellationToken = default)
    {
        db.Devices.Remove(device);
        await db.SaveChangesAsync(cancellationToken);
    }

    //
    //  Helpers
    //

    // Device + catalog entry + optional room name, read-only.
    private IQueryable<DeviceDetails> QueryDetails()
    {
        return db.Devices
            .AsNoTracking()
            .Join(
                db.CompatibleDevices,
                device => device.CompatibleDeviceId,
                model => model.Id,
                (device, model) => new { device, model })
            .Select(row => new DeviceDetails
            {
                Device = row.device,
                Model = row.model,
                RoomName = db.Rooms
                    .Where(room => room.Id == row.device.RoomId)
                    .Select(room => room.Name)
                    .FirstOrDefault()
            });
    }
}
