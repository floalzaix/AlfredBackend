/**
 * REST routes for the platform administration (SUP-02 to SUP-04).
 *
 * All require the "Admin" policy (global User.Role "Admin", with the
 * active-JTI check), like the device catalog of SUP-01. Household
 * admins and users get 403.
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

public static class AdminRoutes
{
    public static void MapAdminRoutes(this IEndpointRouteBuilder mainRouter)
    {
        var admin = mainRouter
            .MapGroup("/admin")
            .WithTags("Administration")
            .RequireAuthorization("Admin");

        // SUP-02: read-only, no control route on purpose.
        admin.MapGet("/households", async (
            AdminController controller, string? search, CancellationToken cancellationToken) =>
                await controller.GetHouseholds(search, cancellationToken))
            .WithName("AdminListHouseholds")
            .Produces<IEnumerable<AdminHouseholdResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        admin.MapGet("/households/{householdId:guid}", async (
            AdminController controller, Guid householdId, CancellationToken cancellationToken) =>
                await controller.GetHousehold(householdId, cancellationToken))
            .WithName("AdminGetHousehold")
            .Produces<AdminHouseholdDetailResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // SUP-03
        admin.MapGet("/users", async (
            AdminController controller, string? search, CancellationToken cancellationToken) =>
                await controller.GetUsers(search, cancellationToken))
            .WithName("AdminListUsers")
            .Produces<IEnumerable<AdminUserResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        admin.MapPatch("/users/{userId:guid}/status", async (
            AdminController controller, ClaimsPrincipal user, Guid userId, SetUserStatusRequestDTO request,
            CancellationToken cancellationToken) =>
                await controller.SetUserStatus(user, userId, request, cancellationToken))
            .WithName("AdminSetUserStatus")
            .Produces<AdminUserResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // SUP-04: ?from=&to= (ISO, UTC) &type=&level=&limit= (max 500).
        admin.MapGet("/logs", async (
            AdminController controller, DateTime? from, DateTime? to, string? type, string? level, int? limit,
            CancellationToken cancellationToken) =>
                await controller.GetLogs(from, to, type, level, limit, cancellationToken))
            .WithName("AdminListLogs")
            .Produces<IEnumerable<SupervisionLogResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
