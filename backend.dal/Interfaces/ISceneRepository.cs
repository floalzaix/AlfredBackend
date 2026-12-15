/**
 * Persistence contract for the scenes (ROU-10).
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.DAL.Interfaces;

//
//  Interface
//

public interface ISceneRepository
{
    // With their lights ordered by position, ordered by name.
    Task<List<Scene>> GetByHouseholdAsync(
        Guid householdId,
        CancellationToken cancellationToken = default);

    /// <summary>Tracked, with its lights. Another household's id gives null.</summary>
    Task<Scene?> GetAsync(
        Guid householdId,
        Guid sceneId,
        CancellationToken cancellationToken = default);

    Task AddAsync(Scene scene, CancellationToken cancellationToken = default);

    // Saves a tracked scene (lights replaced by the caller).
    Task SaveAsync(CancellationToken cancellationToken = default);

    Task DeleteAsync(Scene scene, CancellationToken cancellationToken = default);
}
