/**
 * Controller for the rooms of a household.
 *
 * Reads the current user id from the JWT ("sub" claim) and
 * delegates the business rules to the RoomService.
 */

//
//  Imports
//

using Backend.API.DTOs;
using Backend.BLL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using System.Security.Claims;

namespace Backend.API.Controllers;

//
//  Class
//

public class RoomController(
    IRoomService _roomService
)
{
    //
    //  Methods
    //

    public async Task<IResult> CreateRoom(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        CreateRoomRequestDTO createRoomRequestDTO,
        CancellationToken cancellationToken = default
    )
    {
        Room room = await _roomService.CreateRoomAsync(
            GetUserId(claimsPrincipal),
            householdId,
            createRoomRequestDTO.Name, cancellationToken
        );

        return Results.Created(
            $"/api/households/{householdId}/rooms/{room.Id}",
            ToResponse(room)
        );
    }

    public async Task<IResult> GetRooms(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        CancellationToken cancellationToken = default
    )
    {
        List<RoomSummary> rooms = await _roomService.GetRoomsAsync(
            GetUserId(claimsPrincipal),
            householdId, cancellationToken
        );

        return Results.Ok(rooms.Select(r => new RoomSummaryResponseDTO
        {
            Id = r.Id,
            HouseholdId = r.HouseholdId,
            Name = r.Name,
            DeviceCount = r.DeviceCount
        }));
    }

    public async Task<IResult> RenameRoom(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid roomId,
        UpdateRoomRequestDTO updateRoomRequestDTO,
        CancellationToken cancellationToken = default
    )
    {
        Room room = await _roomService.RenameRoomAsync(
            GetUserId(claimsPrincipal),
            householdId,
            roomId,
            updateRoomRequestDTO.Name, cancellationToken
        );

        return Results.Ok(ToResponse(room));
    }

    public async Task<IResult> DeleteRoom(
        ClaimsPrincipal claimsPrincipal,
        Guid householdId,
        Guid roomId,
        CancellationToken cancellationToken = default
    )
    {
        await _roomService.DeleteRoomAsync(
            GetUserId(claimsPrincipal),
            householdId,
            roomId, cancellationToken
        );

        return Results.NoContent();
    }

    //
    //  Helpers
    //

    private static Guid GetUserId(ClaimsPrincipal claimsPrincipal)
    {
        string? sub = claimsPrincipal.FindFirst("sub")?.Value;

        if (!Guid.TryParse(sub, out Guid userId))
        {
            throw new UnauthorizedException();
        }

        return userId;
    }

    private static RoomResponseDTO ToResponse(Room room)
    {
        return new RoomResponseDTO
        {
            Id = room.Id,
            HouseholdId = room.HouseholdId,
            Name = room.Name
        };
    }
}
