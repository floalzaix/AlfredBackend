using System.Security.Claims;
using Backend.API.Controllers;
using Backend.API.DTOs;

namespace Backend.API.Routes;

public static class HouseholdRoutes {
    public static void MapHouseholdRoutes(this IEndpointRouteBuilder routes) {
        routes.MapGet("/households/{householdId:guid}/members", (Guid householdId, ClaimsPrincipal user, HouseholdController c) => c.MembersAsync(householdId, user)).RequireAuthorization("User").WithTags("Households");
        routes.MapPut("/households/{householdId:guid}/members/{targetId:guid}/role", (Guid householdId, Guid targetId, ChangeRoleRequest request, ClaimsPrincipal user, HouseholdController c) => c.ChangeRoleAsync(householdId, targetId, request, user)).RequireAuthorization("User").WithTags("Households");
        routes.MapDelete("/households/{householdId:guid}/members/{targetId:guid}", (Guid householdId, Guid targetId, ClaimsPrincipal user, HouseholdController c) => c.RemoveAsync(householdId, targetId, user)).RequireAuthorization("User").WithTags("Households");
        routes.MapPost("/households/{householdId:guid}/invitation-code/regenerate", (Guid householdId, ClaimsPrincipal user, HouseholdController c) => c.RegenerateAsync(householdId, user)).RequireAuthorization("User").WithTags("Households");
        routes.MapDelete("/households/{householdId:guid}/invitation-code", (Guid householdId, ClaimsPrincipal user, HouseholdController c) => c.RevokeAsync(householdId, user)).RequireAuthorization("User").WithTags("Households");

        // Redeem a code for the authenticated user.
        routes.MapPost("/households/memberships",
            (JoinHouseholdRequestDTO request, ClaimsPrincipal user, HouseholdController controller) =>
                controller.JoinAsync(request, user))
            .RequireAuthorization("User")
            .WithTags("Households")
            .Produces<JoinedHouseholdDTO>()
            .ProducesValidationProblem()
            .ProducesProblem(401)
            .ProducesProblem(403)
            .ProducesProblem(404)
            .ProducesProblem(409);

        // Return the active invitation code, creating one for an administrator when needed.
        routes.MapPost("/households/{householdId:guid}/invitation-code",
            (Guid householdId, ClaimsPrincipal user, HouseholdController controller) =>
                controller.GenerateAsync(householdId, user))
            .RequireAuthorization("User")
            .WithTags("Households")
            .Produces<InvitationCodeDTO>()
            .ProducesProblem(401)
            .ProducesProblem(403)
            .ProducesProblem(404);
    }
}

