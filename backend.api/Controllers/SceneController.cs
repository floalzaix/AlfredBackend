/**
 * Controller for the scenes of a household (ROU-10).
 *
 * Reads the current user id from the JWT ("sub" claim), turns the DTO
 * into a Scene definition (400 for an unknown layout / effect /
 * direction) and delegates the business rules to the SceneService.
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

public class SceneController(
    ISceneService sceneService
)
{
    //
    //  Methods
    //

    public async Task<IResult> GetScenes(
        ClaimsPrincipal user, Guid householdId, CancellationToken cancellationToken)
    {
        List<SceneView> scenes = await sceneService.GetScenesAsync(GetUserId(user), householdId, cancellationToken);
        return Results.Ok(scenes.Select(ToResponse));
    }

    public async Task<IResult> GetScene(
        ClaimsPrincipal user, Guid householdId, Guid sceneId, CancellationToken cancellationToken)
    {
        SceneView scene = await sceneService.GetSceneAsync(GetUserId(user), householdId, sceneId, cancellationToken);
        return Results.Ok(ToResponse(scene));
    }

    public async Task<IResult> Preview(
        ClaimsPrincipal user, Guid householdId, SaveSceneRequestDTO request, CancellationToken cancellationToken)
    {
        SceneView scene = await sceneService.PreviewAsync(
            GetUserId(user), householdId, ToDefinition(request), cancellationToken);
        return Results.Ok(ToResponse(scene));
    }

    public async Task<IResult> CreateScene(
        ClaimsPrincipal user, Guid householdId, SaveSceneRequestDTO request, CancellationToken cancellationToken)
    {
        SceneView scene = await sceneService.CreateSceneAsync(
            GetUserId(user), householdId, ToDefinition(request), cancellationToken);
        return Results.Created($"/api/households/{householdId}/scenes/{scene.Scene.Id}", ToResponse(scene));
    }

    public async Task<IResult> UpdateScene(
        ClaimsPrincipal user, Guid householdId, Guid sceneId, SaveSceneRequestDTO request,
        CancellationToken cancellationToken)
    {
        SceneView scene = await sceneService.UpdateSceneAsync(
            GetUserId(user), householdId, sceneId, ToDefinition(request), cancellationToken);
        return Results.Ok(ToResponse(scene));
    }

    public async Task<IResult> DeleteScene(
        ClaimsPrincipal user, Guid householdId, Guid sceneId, CancellationToken cancellationToken)
    {
        await sceneService.DeleteSceneAsync(GetUserId(user), householdId, sceneId, cancellationToken);
        return Results.NoContent();
    }

    public async Task<IResult> Apply(
        ClaimsPrincipal user, Guid householdId, Guid sceneId, CancellationToken cancellationToken)
    {
        SceneApplyResult result = await sceneService.ApplyAsync(
            GetUserId(user), householdId, sceneId, cancellationToken);

        return Results.Ok(new SceneApplyResponseDTO(
            result.SceneId,
            result.AppliedAt,
            result.Results
                .Select(item => new SceneCellResultResponseDTO(
                    item.Cell.DeviceId, item.Cell.DeviceName, item.Cell.Position, item.Success, item.Message))
                .ToList()));
    }

    //
    //  Helpers
    //

    private static Scene ToDefinition(SaveSceneRequestDTO request)
    {
        return new Scene
        {
            Name = request.Name,
            Layout = ParseEnum<SceneLayout>(request.Layout, "la disposition"),
            Columns = request.Columns,
            Effect = ParseEnum<SceneEffect>(request.Effect, "l'effet"),
            Direction = ParseEnum<SceneDirection>(request.Direction, "la direction"),
            PrimaryColor = request.PrimaryColor,
            SecondaryColor = request.SecondaryColor ?? request.PrimaryColor,
            Brightness = request.Brightness,
            Devices = request.DeviceIds.Select(deviceId => new SceneDevice { DeviceId = deviceId }).ToList()
        };
    }

    private static TEnum ParseEnum<TEnum>(string value, string label) where TEnum : struct, Enum
    {
        return Enum.TryParse(value, ignoreCase: true, out TEnum parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new BadRequestException($"Valeur invalide pour {label} : « {value} ».");
    }

    private static SceneResponseDTO ToResponse(SceneView view)
    {
        Scene scene = view.Scene;

        return new SceneResponseDTO(
            scene.Id,
            scene.HouseholdId,
            scene.Name,
            scene.Layout.ToString(),
            scene.Columns,
            scene.Effect.ToString(),
            scene.Direction.ToString(),
            scene.PrimaryColor,
            scene.SecondaryColor,
            scene.Brightness,
            view.Cells
                .Select(cell => new SceneCellResponseDTO(
                    cell.DeviceId, cell.DeviceName, cell.Position, cell.Row, cell.Column, cell.Color,
                    cell.Command.Power, cell.Command.Brightness))
                .ToList(),
            scene.CreatedAt);
    }

    private static Guid GetUserId(ClaimsPrincipal user)
    {
        return Guid.TryParse(user.FindFirst("sub")?.Value, out Guid userId)
            ? userId
            : throw new UnauthorizedException();
    }
}
