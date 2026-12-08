using System.Security.Claims;
using Backend.API.DTOs;
using Backend.BLL.Interfaces;
using Backend.Models;

namespace Backend.API.Controllers;

public class HouseholdController(IHouseholdService service) {
    public async Task<IResult> JoinAsync(JoinHouseholdRequestDTO request, ClaimsPrincipal user) {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var userId))
            return Results.Unauthorized();

        var householdId = await service.JoinAsync(request.InvitationCode, userId);
        return Results.Ok(new JoinedHouseholdDTO(householdId));
    }

    public async Task<IResult> GenerateAsync(Guid householdId, ClaimsPrincipal user) {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var userId))
            return Results.Unauthorized();

        var code = await service.GetOrGenerateAsync(householdId, userId);
        return Results.Ok(new InvitationCodeDTO(code));
    }
    public async Task<IResult> MembersAsync(Guid householdId, ClaimsPrincipal user) {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var id)) return Results.Unauthorized();
        return Results.Ok(await service.ListMembersAsync(householdId, id));
    }
    public async Task<IResult> ChangeRoleAsync(Guid householdId, Guid targetId, ChangeRoleRequest request, ClaimsPrincipal user) {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var id)) return Results.Unauthorized();
        if (!Enum.TryParse<HouseholdRole>(request.Role, true, out var role) || !Enum.IsDefined(role) ||
            (request.Role != "Admin" && request.Role != "Member")) return Results.BadRequest();
        await service.ChangeRoleAsync(householdId, id, targetId, role);
        return Results.NoContent();
    }
    public async Task<IResult> RemoveAsync(Guid householdId, Guid targetId, ClaimsPrincipal user) {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var id)) return Results.Unauthorized();
        await service.RemoveMemberAsync(householdId, id, targetId);
        return Results.NoContent();
    }
    public async Task<IResult> RegenerateAsync(Guid householdId, ClaimsPrincipal user) {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var id)) return Results.Unauthorized();
        return Results.Ok(new InvitationCodeDTO(await service.RegenerateAsync(householdId, id)));
    }
    public async Task<IResult> RevokeAsync(Guid householdId, ClaimsPrincipal user) {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var id)) return Results.Unauthorized();
        await service.RevokeAsync(householdId, id);
        return Results.NoContent();
    }
}
