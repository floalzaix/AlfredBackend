using System.Security.Claims;
using Backend.API.Controllers;
using Backend.API.DTOs;

namespace Backend.API.Routes;

public static class HouseholdRoutes {
    public static void MapHouseholdRoutes(this IEndpointRouteBuilder routes) {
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

