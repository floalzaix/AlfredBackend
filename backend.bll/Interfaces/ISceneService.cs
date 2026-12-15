/**
 * Business contract for the scenes (ROU-10).
 *
 * Definitions are passed as unsaved Scene objects whose Devices list
 * gives the lights in order (position = index).
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.BLL.Interfaces;

//
//  Interface
//

public interface ISceneService
{
    // Members
    Task<List<SceneView>> GetScenesAsync(
        Guid userId, Guid householdId, CancellationToken cancellationToken = default);

    Task<SceneView> GetSceneAsync(
        Guid userId, Guid householdId, Guid sceneId, CancellationToken cancellationToken = default);

    // What a definition would give, without saving or applying it.
    Task<SceneView> PreviewAsync(
        Guid userId, Guid householdId, Scene definition, CancellationToken cancellationToken = default);

    // Members: every light changes at once.
    Task<SceneApplyResult> ApplyAsync(
        Guid userId, Guid householdId, Guid sceneId, CancellationToken cancellationToken = default);

    // Admins
    Task<SceneView> CreateSceneAsync(
        Guid userId, Guid householdId, Scene definition, CancellationToken cancellationToken = default);

    Task<SceneView> UpdateSceneAsync(
        Guid userId, Guid householdId, Guid sceneId, Scene definition,
        CancellationToken cancellationToken = default);

    Task DeleteSceneAsync(
        Guid userId, Guid householdId, Guid sceneId, CancellationToken cancellationToken = default);
}
