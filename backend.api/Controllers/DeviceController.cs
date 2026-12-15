/**
 * Controller for the device catalog and the devices of a household.
 *
 * Reads the current user id from the JWT ("sub" claim) and
 * delegates the business rules to the DeviceService.
 */

//
//  Imports
//

using Backend.API.DTOs;
using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.Models;
using Backend.Models.Exceptions;

using System.Security.Claims;

namespace Backend.API.Controllers;

//
//  Class
//

public class DeviceController(
    IDeviceService deviceService
)
{
    public async Task<IResult> GetSensorHistory(ClaimsPrincipal user, Guid householdId, Guid deviceId,
        SensorHistoryRequestDTO request, CancellationToken cancellationToken)
    {
        var history = await deviceService.GetSensorHistoryAsync(
            GetUserId(user), householdId, deviceId, request.Period ?? "24h", cancellationToken);
        return Results.Ok(new SensorHistoryResponseDTO(history.Period, history.From, history.To,
            history.Readings.Select(r => new DeviceReadingResponseDTO(r.Key, r.Value, r.Unit, r.MeasuredAt)).ToArray()));
    }

    //
    //  Methods
    //

    public async Task<IResult> GetManagedCatalog(CancellationToken cancellationToken)
    {
        var entries = await deviceService.GetManagedCatalogAsync(cancellationToken);
        return Results.Ok(entries.Select(ToManagedResponse));
    }

    public async Task<IResult> CreateCatalogEntry(
        SaveCatalogEntryRequestDTO request, CancellationToken cancellationToken)
    {
        var entry = await deviceService.CreateCatalogEntryAsync(
            request.Name, request.Manufacturer, request.Type!.Value, request.Protocol!.Value,
            request.SupportsColor, cancellationToken);
        return Results.Created("/api/admin/device-catalog", ToManagedResponse(entry));
    }

    public async Task<IResult> UpdateCatalogEntry(
        Guid entryId, SaveCatalogEntryRequestDTO request, CancellationToken cancellationToken)
    {
        var entry = await deviceService.UpdateCatalogEntryAsync(
            entryId, request.Name, request.Manufacturer, request.Type!.Value, request.Protocol!.Value,
            request.SupportsColor, cancellationToken);
        return Results.Ok(ToManagedResponse(entry));
    }

    public async Task<IResult> SetCatalogEntryStatus(
        Guid entryId, SetCatalogEntryStatusRequestDTO request, CancellationToken cancellationToken)
    {
        var entry = await deviceService.SetCatalogEntryStatusAsync(
            entryId, request.IsActive!.Value, cancellationToken);
        return Results.Ok(ToManagedResponse(entry));
    }

    private static ManagedCatalogEntryResponseDTO ToManagedResponse(CompatibleDevice entry)
    {
        return new(entry.Id, entry.Name, entry.Manufacturer,
            entry.Type.ToString(), entry.Protocol.ToString(), entry.SupportsColor, entry.IsActive);
    }

    public async Task<IResult> GetCatalog(CancellationToken cancellationToken)
    {
        List<CompatibleDevice> catalog = await deviceService.GetCatalogAsync(
            cancellationToken);

        return Results.Ok(catalog.Select(ToResponse));
    }

    public async Task<IResult> GetDevices(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        CancellationToken cancellationToken)
    {
        List<DeviceWithState> devices = await deviceService.GetDevicesAsync(
            GetUserId(claimsPrincipal),
            householdId,
            cancellationToken);

        return Results.Ok(devices.Select(ToResponse));
    }

    public async Task<IResult> ConnectDevice(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        ConnectDeviceRequestDTO request,
        CancellationToken cancellationToken)
    {
        DeviceWithState device = await deviceService.ConnectDeviceAsync(
            GetUserId(claimsPrincipal),
            householdId,
            request.CompatibleDeviceId!.Value,
            request.Name,
            request.Description,
            request.RoomId,
            cancellationToken);

        return Results.Created(
            $"/api/households/{householdId}/devices/{device.Details.Device.Id}",
            ToResponse(device));
    }

    public async Task<IResult> UpdateDevice(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid deviceId,
        UpdateDeviceRequestDTO request,
        CancellationToken cancellationToken)
    {
        DeviceWithState device = await deviceService.UpdateDeviceAsync(
            GetUserId(claimsPrincipal),
            householdId,
            deviceId,
            request.Name,
            request.Description,
            request.RoomId,
            cancellationToken);

        return Results.Ok(ToResponse(device));
    }

    // PIE-04
    public async Task<IResult> GetRoomDevices(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        List<DeviceWithState> devices = await deviceService.GetRoomDevicesAsync(
            GetUserId(claimsPrincipal),
            householdId,
            roomId,
            cancellationToken);

        return Results.Ok(devices.Select(ToResponse));
    }

    // PIE-03 / PIE-06
    public async Task<IResult> MoveDevice(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid deviceId,
        MoveDeviceRequestDTO request,
        CancellationToken cancellationToken)
    {
        DeviceWithState device = await deviceService.MoveDeviceAsync(
            GetUserId(claimsPrincipal),
            householdId,
            deviceId,
            request.RoomId,
            cancellationToken);

        return Results.Ok(ToResponse(device));
    }

    // CTL-04
    public async Task<IResult> GetDevice(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        DeviceWithState device = await deviceService.GetDeviceAsync(
            GetUserId(claimsPrincipal),
            householdId,
            deviceId,
            cancellationToken);

        return Results.Ok(ToResponse(device));
    }

    // CTL-01 to CTL-03
    public async Task<IResult> SendCommand(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid deviceId,
        DeviceCommandRequestDTO request,
        CancellationToken cancellationToken)
    {
        DeviceWithState device = await deviceService.SendCommandAsync(
            GetUserId(claimsPrincipal),
            householdId,
            deviceId,
            new DeviceCommand(
                request.Power,
                request.Brightness,
                request.Color,
                request.Position,
                ParseCycle(request.Cycle),
                request.Program,
                request.Target),
            cancellationToken);

        return Results.Ok(ToResponse(device));
    }

    public async Task<IResult> DeleteDevice(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        await deviceService.DeleteDeviceAsync(
            GetUserId(claimsPrincipal),
            householdId,
            deviceId,
            cancellationToken);

        return Results.NoContent();
    }

    //
    //  Helpers
    //

    internal static CompatibleDeviceResponseDTO ToResponse(CompatibleDevice model)
    {
        return new CompatibleDeviceResponseDTO(
            model.Id,
            model.Name,
            model.Manufacturer,
            model.Type.ToString(),
            model.Protocol.ToString(),
            model.SupportsColor,
            ApplianceCatalog.Programs(model.Type)
                .Select(program => new ApplianceProgramResponseDTO(program.Name, program.Minutes))
                .ToList());
    }

    // EVO-03: null when absent, 400 when unknown.
    internal static ApplianceCycleAction? ParseCycle(string? cycle)
    {
        if (cycle is null)
        {
            return null;
        }

        return Enum.TryParse(cycle, ignoreCase: true, out ApplianceCycleAction action) && Enum.IsDefined(action)
            ? action
            : throw new BadRequestException(
                $"Action de cycle invalide : « {cycle} » (Start, Pause, Resume ou Stop).");
    }

    // Also used by the read-only maintenance view (SUP-02).
    internal static DeviceResponseDTO ToResponse(DeviceWithState device)
    {
        Device entity = device.Details.Device;

        return new DeviceResponseDTO(
            entity.Id,
            entity.HouseholdId,
            entity.Name,
            entity.Description,
            entity.RoomId,
            device.Details.RoomName,
            ToResponse(device.Details.Model),
            device.State.Status.ToString(),
            device.State.Readings
                .Select(r => new DeviceReadingResponseDTO(r.Key, r.Value, r.Unit, r.MeasuredAt))
                .ToList());
    }

    private static Guid GetUserId(ClaimsPrincipal claimsPrincipal)
    {
        string? sub = claimsPrincipal.FindFirst("sub")?.Value;

        if (!Guid.TryParse(sub, out Guid userId))
        {
            throw new UnauthorizedException();
        }

        return userId;
    }
}
