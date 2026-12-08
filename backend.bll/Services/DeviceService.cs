/**
 * Service for the devices of a household (APP stories).
 *
 * - APP-01: catalog of compatible devices (type + protocol).
 * - APP-02: an admin connects a catalog device to the household.
 * - APP-03: members list the devices with their room and status.
 * - APP-05 / APP-06: an admin edits or removes a device.
 * - PIE-03 / PIE-06: an admin puts a device in a room, moves it or
 *   takes it out of its room.
 * - PIE-04: members see the devices of one room.
 *
 * Same access rules as the rooms (HouseholdMember.Role):
 *   - not a member of the household -> 404
 *   - member but not admin          -> 403
 *
 * Status and values come from the protocol layer (APP-04), never
 * from the database, so simulated and real devices look the same.
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

namespace Backend.BLL.Services;

//
//  Class
//

public class DeviceService(
    IDeviceRepository deviceRepository,
    IHouseholdRepository householdRepository,
    IRoomRepository roomRepository,
    IEnumerable<IDeviceProtocol> protocols
) : IDeviceService
{
    //
    //  Methods
    //

    //
    //  Methods — platform catalog (SUP-01)
    //

    public Task<List<CompatibleDevice>> GetManagedCatalogAsync(CancellationToken cancellationToken)
    {
        return deviceRepository.GetManagedCatalogAsync(cancellationToken);
    }

    public async Task<CompatibleDevice> CreateCatalogEntryAsync(
        string name, string manufacturer, DeviceType type, DeviceProtocol protocol,
        CancellationToken cancellationToken)
    {
        var entry = new CompatibleDevice
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Manufacturer = manufacturer.Trim(),
            Type = type,
            Protocol = protocol,
            IsActive = true
        };
        await deviceRepository.AddCatalogEntryAsync(entry, cancellationToken);
        return entry;
    }

    public async Task<CompatibleDevice> UpdateCatalogEntryAsync(
        Guid entryId, string name, string manufacturer, DeviceType type, DeviceProtocol protocol,
        CancellationToken cancellationToken)
    {
        CompatibleDevice entry = await this.GetCatalogEntryOrThrowAsync(entryId, cancellationToken);
        entry.Name = name.Trim();
        entry.Manufacturer = manufacturer.Trim();
        entry.Type = type;
        entry.Protocol = protocol;
        // Editing metadata must not silently reactivate an inactive entry.
        await deviceRepository.UpdateCatalogEntryAsync(entry, cancellationToken);
        return entry;
    }

    public async Task<CompatibleDevice> SetCatalogEntryStatusAsync(
        Guid entryId, bool isActive, CancellationToken cancellationToken)
    {
        CompatibleDevice entry = await this.GetCatalogEntryOrThrowAsync(entryId, cancellationToken);
        entry.IsActive = isActive;
        // Keep the entry and its FK references: existing devices remain usable.
        await deviceRepository.UpdateCatalogEntryAsync(entry, cancellationToken);
        return entry;
    }

    private async Task<CompatibleDevice> GetCatalogEntryOrThrowAsync(
        Guid entryId, CancellationToken cancellationToken)
    {
        return await deviceRepository.GetCatalogEntryAsync(entryId, cancellationToken)
            ?? throw new NotFoundException("Appareil introuvable dans le catalogue.");
    }

    public Task<List<CompatibleDevice>> GetCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        return deviceRepository.GetActiveCatalogAsync(cancellationToken);
    }

    public async Task<List<DeviceWithState>> GetDevicesAsync(
        Guid userId,
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);

        List<DeviceDetails> devices = await deviceRepository
            .GetDetailsByHouseholdAsync(householdId, cancellationToken);

        return await this.WithStatesAsync(devices, cancellationToken);
    }

    /**
     * PIE-04: every device of the room with its state or last value.
     * Unknown room (or another household's) -> 404.
     */
    public async Task<List<DeviceWithState>> GetRoomDevicesAsync(
        Guid userId,
        Guid householdId,
        Guid roomId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        await this.GetRoomNameOrThrowAsync(householdId, roomId);

        List<DeviceDetails> devices = await deviceRepository
            .GetDetailsByRoomAsync(householdId, roomId, cancellationToken);

        return await this.WithStatesAsync(devices, cancellationToken);
    }

    /**
     * PIE-03 / PIE-06: put a device of the household in a room, move
     * it, or take it out (roomId null).
     *
     * Only devices already connected to the household can be placed
     * (another household's id -> 404). A device has a single RoomId,
     * so it is in one room at a time. The device keeps its id and is
     * not re-paired: its state and history follow it.
     */
    public async Task<DeviceWithState> MoveDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        Guid? roomId,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId,
            userId,
            "Seul un administrateur du foyer peut changer la pièce d'un appareil.",
            cancellationToken);

        DeviceDetails details = await this.GetDeviceOrThrowAsync(
            householdId,
            deviceId,
            cancellationToken);

        string? roomName = await this.GetRoomNameOrThrowAsync(householdId, roomId);

        if (details.Device.RoomId != roomId)
        {
            details.Device.RoomId = roomId;
            await deviceRepository.UpdateAsync(details.Device, cancellationToken);
        }

        details.RoomName = roomName;

        return await this.WithStateAsync(details, cancellationToken);
    }

    public async Task<DeviceWithState> ConnectDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid compatibleDeviceId,
        string name,
        string? description,
        Guid? roomId,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId,
            userId,
            "Seul un administrateur du foyer peut connecter un appareil.",
            cancellationToken);

        CompatibleDevice model = await deviceRepository.GetCatalogEntryAsync(
            compatibleDeviceId,
            cancellationToken)
            ?? throw new NotFoundException("Appareil introuvable dans le catalogue.");

        if (!model.IsActive)
        {
            throw new ConflictException(
                "Cet appareil n'est plus proposé dans le catalogue.");
        }

        string trimmedName = name.Trim();
        await this.EnsureNameFreeAsync(householdId, trimmedName, null, cancellationToken);
        string? roomName = await this.GetRoomNameOrThrowAsync(householdId, roomId);

        var device = new Device
        {
            Id = Guid.NewGuid(),
            HouseholdId = householdId,
            RoomId = roomId,
            CompatibleDeviceId = model.Id,
            Name = trimmedName,
            Description = Normalize(description),
            CreatedAt = DateTime.UtcNow
        };

        // Pair first: a device the protocol refuses is not saved.
        DeviceState state = await this.ProtocolFor(model)
            .ConnectAsync(device, model, cancellationToken);

        await deviceRepository.AddAsync(device, cancellationToken);

        return new DeviceWithState(
            new DeviceDetails { Device = device, Model = model, RoomName = roomName },
            state);
    }

    public async Task<DeviceWithState> UpdateDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        string name,
        string? description,
        Guid? roomId,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId,
            userId,
            "Seul un administrateur du foyer peut modifier un appareil.",
            cancellationToken);

        DeviceDetails details = await this.GetDeviceOrThrowAsync(
            householdId,
            deviceId,
            cancellationToken);

        string trimmedName = name.Trim();
        await this.EnsureNameFreeAsync(householdId, trimmedName, deviceId, cancellationToken);
        string? roomName = await this.GetRoomNameOrThrowAsync(householdId, roomId);

        details.Device.Name = trimmedName;
        details.Device.Description = Normalize(description);
        details.Device.RoomId = roomId;
        details.RoomName = roomName;

        await deviceRepository.UpdateAsync(details.Device, cancellationToken);

        return await this.WithStateAsync(details, cancellationToken);
    }

    /**
     * APP-06. Routines do not exist yet: when they do (ROU stories),
     * the routines using this device must be reported or updated here.
     */
    public async Task DeleteDeviceAsync(
        Guid userId,
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId,
            userId,
            "Seul un administrateur du foyer peut supprimer un appareil.",
            cancellationToken);

        DeviceDetails details = await this.GetDeviceOrThrowAsync(
            householdId,
            deviceId,
            cancellationToken);

        await this.ProtocolFor(details.Model)
            .DisconnectAsync(details.Device, cancellationToken);
        await deviceRepository.DeleteAsync(details.Device, cancellationToken);
    }

    //
    //  Helpers
    //

    private async Task<List<DeviceWithState>> WithStatesAsync(
        List<DeviceDetails> devices,
        CancellationToken cancellationToken)
    {
        var result = new List<DeviceWithState>(devices.Count);
        foreach (DeviceDetails details in devices)
        {
            result.Add(await this.WithStateAsync(details, cancellationToken));
        }

        return result;
    }

    private async Task<DeviceWithState> WithStateAsync(
        DeviceDetails details,
        CancellationToken cancellationToken)
    {
        DeviceState state = await this.ProtocolFor(details.Model)
            .GetStateAsync(details.Device, details.Model, cancellationToken);

        return new DeviceWithState(details, state);
    }

    // First registered driver that speaks the protocol (see IDeviceProtocol).
    private IDeviceProtocol ProtocolFor(CompatibleDevice model)
    {
        return protocols.FirstOrDefault(protocol => protocol.Supports(model.Protocol))
            ?? throw new ConflictException(
                $"Le protocole {model.Protocol} n'est pas encore pris en charge.");
    }

    private async Task EnsureNameFreeAsync(
        Guid householdId,
        string name,
        Guid? excludedDeviceId,
        CancellationToken cancellationToken)
    {
        if (await deviceRepository.ExistsByNameAsync(
                householdId,
                name,
                excludedDeviceId,
                cancellationToken))
        {
            throw new ConflictException(
                "Un appareil porte déjà ce nom dans ce foyer.");
        }
    }

    // The room must belong to the same household.
    private async Task<string?> GetRoomNameOrThrowAsync(Guid householdId, Guid? roomId)
    {
        if (roomId is null)
        {
            return null;
        }

        Room room = await roomRepository.GetByIdAsync(householdId, roomId.Value)
            ?? throw new NotFoundException("Pièce introuvable.");

        return room.Name;
    }

    private async Task<DeviceDetails> GetDeviceOrThrowAsync(
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        return await deviceRepository.GetDetailsAsync(
            householdId,
            deviceId,
            cancellationToken)
            ?? throw new NotFoundException("Appareil introuvable.");
    }

    private async Task<HouseholdMember> GetAdminOrThrowAsync(
        Guid householdId,
        Guid userId,
        string forbiddenMessage,
        CancellationToken cancellationToken)
    {
        HouseholdMember member = await this.GetMemberOrThrowAsync(
            householdId,
            userId,
            cancellationToken);

        if (member.Role != HouseholdRole.Admin)
        {
            throw new ForbiddenException(forbiddenMessage);
        }

        return member;
    }

    private async Task<HouseholdMember> GetMemberOrThrowAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await householdRepository.GetMemberAsync(
            householdId,
            userId,
            cancellationToken)
            ?? throw new NotFoundException("Foyer introuvable.");
    }

    private static string? Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
