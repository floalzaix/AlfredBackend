/**
 * REST routes for the routines of a household (ROU stories).
 *
 * Members: list, read, run, history. Admins: create, edit, delete,
 * enable / disable (403 for members). Non-members: 404.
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

public static class RoutineRoutes
{
    public static void MapRoutineRoutes(this IEndpointRouteBuilder mainRouter)
    {
        var routines = mainRouter
            .MapGroup("/households/{householdId:guid}/routines")
            .WithTags("Routines")
            .RequireAuthorization("User");

        // ROU-02
        routines.MapGet("/", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId,
            CancellationToken cancellationToken) =>
                await controller.GetRoutines(user, householdId, cancellationToken))
            .WithName("ListRoutines")
            .Produces<IEnumerable<RoutineResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ROU-01 / ROU-07 / ROU-09
        routines.MapPost("/", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId,
            SaveRoutineRequestDTO request, CancellationToken cancellationToken) =>
                await controller.CreateRoutine(user, householdId, request, cancellationToken))
            .WithName("CreateRoutine")
            .Produces<RoutineResponseDTO>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        routines.MapGet("/{routineId:guid}", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId, Guid routineId,
            CancellationToken cancellationToken) =>
                await controller.GetRoutine(user, householdId, routineId, cancellationToken))
            .WithName("GetRoutine")
            .Produces<RoutineResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ROU-05
        routines.MapPut("/{routineId:guid}", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId, Guid routineId,
            SaveRoutineRequestDTO request, CancellationToken cancellationToken) =>
                await controller.UpdateRoutine(user, householdId, routineId, request, cancellationToken))
            .WithName("UpdateRoutine")
            .Produces<RoutineResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        routines.MapDelete("/{routineId:guid}", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId, Guid routineId,
            CancellationToken cancellationToken) =>
                await controller.DeleteRoutine(user, householdId, routineId, cancellationToken))
            .WithName("DeleteRoutine")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ROU-06
        routines.MapPatch("/{routineId:guid}/status", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId, Guid routineId,
            SetRoutineStatusRequestDTO request, CancellationToken cancellationToken) =>
                await controller.SetStatus(user, householdId, routineId, request, cancellationToken))
            .WithName("SetRoutineStatus")
            .Produces<RoutineResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ROU-03: any member, also when the routine is disabled (ROU-06 choice).
        routines.MapPost("/{routineId:guid}/run", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId, Guid routineId,
            CancellationToken cancellationToken) =>
                await controller.Run(user, householdId, routineId, cancellationToken))
            .WithName("RunRoutine")
            .Produces<RoutineRunResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ROU-08
        routines.MapGet("/{routineId:guid}/runs", async (
            RoutineController controller, ClaimsPrincipal user, Guid householdId, Guid routineId,
            CancellationToken cancellationToken) =>
                await controller.GetRuns(user, householdId, routineId, cancellationToken))
            .WithName("ListRoutineRuns")
            .Produces<IEnumerable<RoutineRunResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
