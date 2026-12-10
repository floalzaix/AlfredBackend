/**
 * Routes for the rooms of a household.
 *
 * Rooms are nested under their household:
 *   /households/{householdId}/rooms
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

public static class RoomRoutes
{
    public static void MapRoomRoutes(this IEndpointRouteBuilder mainRouter)
    {
        var roomRouter = mainRouter
            .MapGroup("/households/{householdId:guid}/rooms")
            .WithTags("Rooms")
            .RequireAuthorization("User");

        //
        //  Routes
        //

        // PIE-02: list the rooms of the household (any member)
        roomRouter.MapGet("/", async (
            RoomController roomController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId, CancellationToken cancellationToken
        ) =>
        {
            return await roomController.GetRooms(claimsPrincipal, householdId, cancellationToken);
        })
        .Produces<List<RoomSummaryResponseDTO>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

        // PIE-01: create a room (household admin only)
        roomRouter.MapPost("/", async (
            RoomController roomController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            CreateRoomRequestDTO createRoomRequestDTO, CancellationToken cancellationToken
        ) =>
        {
            return await roomController.CreateRoom(
                claimsPrincipal,
                householdId,
                createRoomRequestDTO, cancellationToken
            );
        })
        .Produces<RoomResponseDTO>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // PIE-05: rename a room (household admin only)
        roomRouter.MapPatch("/{roomId:guid}", async (
            RoomController roomController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid roomId,
            UpdateRoomRequestDTO updateRoomRequestDTO, CancellationToken cancellationToken
        ) =>
        {
            return await roomController.RenameRoom(
                claimsPrincipal,
                householdId,
                roomId,
                updateRoomRequestDTO, cancellationToken
            );
        })
        .Produces<RoomResponseDTO>(StatusCodes.Status200OK)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // PIE-05: delete a room (household admin only)
        roomRouter.MapDelete("/{roomId:guid}", async (
            RoomController roomController,
            ClaimsPrincipal claimsPrincipal,
            Guid householdId,
            Guid roomId, CancellationToken cancellationToken
        ) =>
        {
            return await roomController.DeleteRoom(
                claimsPrincipal,
                householdId,
                roomId, cancellationToken
            );
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
