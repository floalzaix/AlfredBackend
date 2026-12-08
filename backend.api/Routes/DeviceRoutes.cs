/**
 * REST routes for the device catalog and the devices of a household.
 */

//
//  Imports
//

using Backend.API.Controllers;
using Backend.API.DTOs;

using System.Security.Claims;

namespace Backend.API.Routes;

//
//  Class
//

public static class DeviceRoutes
{
    public static void MapDeviceRoutes(this IEndpointRouteBuilder mainRouter)
    {
        //
        //  Catalog
        //

        // APP-01: compatible devices with their type and protocol.
        mainRouter.MapGet("/devices/catalog", async (
            DeviceController deviceController,
            CancellationToken cancellationToken) =>
                await deviceController.GetCatalog(cancellationToken))
            .WithName("GetDeviceCatalog")
            .WithTags("Devices")
            .RequireAuthorization("User")
            .Produces<IEnumerable<CompatibleDeviceResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        //
        //  Platform catalog (SUP-01)
        //

        var catalog = mainRouter.MapGroup("/admin/device-catalog")
            .WithTags("Device catalog administration")
            .RequireAuthorization("Admin");

        catalog.MapGet("/", async (DeviceController controller, CancellationToken cancellationToken) =>
                await controller.GetManagedCatalog(cancellationToken))
            .WithName("GetManagedDeviceCatalog")
            .Produces<IEnumerable<ManagedCatalogEntryResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        catalog.MapPost("/", async (
            DeviceController controller, SaveCatalogEntryRequestDTO request,
            CancellationToken cancellationToken) =>
                await controller.CreateCatalogEntry(request, cancellationToken))
            .WithName("CreateDeviceCatalogEntry")
            .Produces<ManagedCatalogEntryResponseDTO>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        catalog.MapPut("/{entryId:guid}", async (
            DeviceController controller, Guid entryId, SaveCatalogEntryRequestDTO request,
            CancellationToken cancellationToken) =>
                await controller.UpdateCatalogEntry(entryId, request, cancellationToken))
            .WithName("UpdateDeviceCatalogEntry")
            .Produces<ManagedCatalogEntryResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        catalog.MapPatch("/{entryId:guid}", async (
            DeviceController controller, Guid entryId, SetCatalogEntryStatusRequestDTO request,
            CancellationToken cancellationToken) =>
                await controller.SetCatalogEntryStatus(entryId, request, cancellationToken))
            .WithName("SetDeviceCatalogEntryStatus")
            .Produces<ManagedCatalogEntryResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        //
        //  Household devices
        //

        var devices = mainRouter
            .MapGroup("/households/{householdId:guid}/devices")
            .WithTags("Devices")
            .RequireAuthorization("User");

        devices.MapGet("/{deviceId:guid}/readings", async (
            DeviceController controller, ClaimsPrincipal user, Guid householdId, Guid deviceId,
            [AsParameters] SensorHistoryRequestDTO request, CancellationToken cancellationToken) =>
                await controller.GetSensorHistory(user, householdId, deviceId, request, cancellationToken))
            .WithName("GetSensorHistory")
            .Produces<SensorHistoryResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // APP-03: any member.
        devices.MapGet("/", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            CancellationToken cancellationToken) =>
                await deviceController.GetDevices(
                    claimsPrincipal,
                    householdId,
                    cancellationToken))
            .WithName("ListHouseholdDevices")
            .Produces<IEnumerable<DeviceResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // APP-02: household admin only.
        devices.MapPost("/", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            ConnectDeviceRequestDTO request,
            CancellationToken cancellationToken) =>
                await deviceController.ConnectDevice(
                    claimsPrincipal,
                    householdId,
                    request,
                    cancellationToken))
            .WithName("ConnectHouseholdDevice")
            .Produces<DeviceResponseDTO>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // APP-05: household admin only.
        devices.MapPut("/{deviceId:guid}", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid deviceId,
            UpdateDeviceRequestDTO request,
            CancellationToken cancellationToken) =>
                await deviceController.UpdateDevice(
                    claimsPrincipal,
                    householdId,
                    deviceId,
                    request,
                    cancellationToken))
            .WithName("UpdateHouseholdDevice")
            .Produces<DeviceResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // CTL-04: current state of one device (any member).
        devices.MapGet("/{deviceId:guid}", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid deviceId,
            CancellationToken cancellationToken) =>
                await deviceController.GetDevice(
                    claimsPrincipal,
                    householdId,
                    deviceId,
                    cancellationToken))
            .WithName("GetHouseholdDevice")
            .Produces<DeviceResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // CTL-01 to CTL-03: any member or admin; stranger -> 403,
        // unsupported command -> 400, offline device -> 409.
        devices.MapPost("/{deviceId:guid}/commands", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid deviceId,
            DeviceCommandRequestDTO request,
            CancellationToken cancellationToken) =>
                await deviceController.SendCommand(
                    claimsPrincipal,
                    householdId,
                    deviceId,
                    request,
                    cancellationToken))
            .WithName("SendDeviceCommand")
            .Produces<DeviceResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // PIE-03 / PIE-06: put a device in a room, move it or take it
        // out (roomId null). Household admin only.
        devices.MapPut("/{deviceId:guid}/room", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid deviceId,
            MoveDeviceRequestDTO request,
            CancellationToken cancellationToken) =>
                await deviceController.MoveDevice(
                    claimsPrincipal,
                    householdId,
                    deviceId,
                    request,
                    cancellationToken))
            .WithName("MoveHouseholdDevice")
            .Produces<DeviceResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // APP-06: household admin only.
        devices.MapDelete("/{deviceId:guid}", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid deviceId,
            CancellationToken cancellationToken) =>
                await deviceController.DeleteDevice(
                    claimsPrincipal,
                    householdId,
                    deviceId,
                    cancellationToken))
            .WithName("DeleteHouseholdDevice")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        //
        //  Devices of a room
        //

        // PIE-04: any member; unknown room -> 404.
        mainRouter.MapGet("/households/{householdId:guid}/rooms/{roomId:guid}/devices", async (
            DeviceController deviceController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid roomId,
            CancellationToken cancellationToken) =>
                await deviceController.GetRoomDevices(
                    claimsPrincipal,
                    householdId,
                    roomId,
                    cancellationToken))
            .WithName("ListRoomDevices")
            .WithTags("Devices")
            .RequireAuthorization("User")
            .Produces<IEnumerable<DeviceResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
