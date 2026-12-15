/**
 * REST routes for the scenes of a household (ROU-10).
 *
 * Members: list, read, preview, apply. Admins: create, edit, delete
 * (403 for members). Non-members: 404.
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

public static class SceneRoutes
{
    public static void MapSceneRoutes(this IEndpointRouteBuilder mainRouter)
    {
        var scenes = mainRouter
            .MapGroup("/households/{householdId:guid}/scenes")
            .WithTags("Scenes")
            .RequireAuthorization("User");

        scenes.MapGet("/", async (
            SceneController controller, ClaimsPrincipal user, Guid householdId,
            CancellationToken cancellationToken) =>
                await controller.GetScenes(user, householdId, cancellationToken))
            .WithName("ListScenes")
            .Produces<IEnumerable<SceneResponseDTO>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        scenes.MapPost("/", async (
            SceneController controller, ClaimsPrincipal user, Guid householdId,
            SaveSceneRequestDTO request, CancellationToken cancellationToken) =>
                await controller.CreateScene(user, householdId, request, cancellationToken))
            .WithName("CreateScene")
            .Produces<SceneResponseDTO>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Colors each light would get, without saving or applying.
        scenes.MapPost("/preview", async (
            SceneController controller, ClaimsPrincipal user, Guid householdId,
            SaveSceneRequestDTO request, CancellationToken cancellationToken) =>
                await controller.Preview(user, householdId, request, cancellationToken))
            .WithName("PreviewScene")
            .Produces<SceneResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        scenes.MapGet("/{sceneId:guid}", async (
            SceneController controller, ClaimsPrincipal user, Guid householdId, Guid sceneId,
            CancellationToken cancellationToken) =>
                await controller.GetScene(user, householdId, sceneId, cancellationToken))
            .WithName("GetScene")
            .Produces<SceneResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        scenes.MapPut("/{sceneId:guid}", async (
            SceneController controller, ClaimsPrincipal user, Guid householdId, Guid sceneId,
            SaveSceneRequestDTO request, CancellationToken cancellationToken) =>
                await controller.UpdateScene(user, householdId, sceneId, request, cancellationToken))
            .WithName("UpdateScene")
            .Produces<SceneResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        scenes.MapDelete("/{sceneId:guid}", async (
            SceneController controller, ClaimsPrincipal user, Guid householdId, Guid sceneId,
            CancellationToken cancellationToken) =>
                await controller.DeleteScene(user, householdId, sceneId, cancellationToken))
            .WithName("DeleteScene")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Coordinated: every light changes at once; one result per light.
        scenes.MapPost("/{sceneId:guid}/apply", async (
            SceneController controller, ClaimsPrincipal user, Guid householdId, Guid sceneId,
            CancellationToken cancellationToken) =>
                await controller.Apply(user, householdId, sceneId, cancellationToken))
            .WithName("ApplyScene")
            .Produces<SceneApplyResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
