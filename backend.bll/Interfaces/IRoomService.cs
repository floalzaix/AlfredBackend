/**
 * Interface for the RoomService.
 */

//
//  Imports
//

namespace Backend.BLL.Interfaces;

using Backend.Models;

//
//  Interface
//

public interface IRoomService
{
    Task<Room> CreateRoomAsync(Guid userId, Guid householdId, string name,
        CancellationToken cancellationToken = default);
    Task<List<RoomSummary>> GetRoomsAsync(Guid userId, Guid householdId,
        CancellationToken cancellationToken = default);
    Task<Room> RenameRoomAsync(
        Guid userId,
        Guid householdId,
        Guid roomId,
        string name,
        CancellationToken cancellationToken = default
    );
    Task DeleteRoomAsync(Guid userId, Guid householdId, Guid roomId,
        CancellationToken cancellationToken = default);
}
