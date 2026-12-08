/**
 * Handles the database interactions for the scenes (ROU-10).
 */

//
//  Imports
//

using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.EntityFrameworkCore;

namespace Backend.DAL.Repositories;

//
//  Class
//

public class SceneRepository(
    AppDbContext db
) : ISceneRepository
{
    //
    //  Methods
    //

    public Task<List<Scene>> GetByHouseholdAsync(
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        return this.WithDevices()
            .AsNoTracking()
            .Where(scene => scene.HouseholdId == householdId)
            .OrderBy(scene => scene.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<Scene?> GetAsync(
        Guid householdId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        return this.WithDevices()
            .SingleOrDefaultAsync(
                scene => scene.Id == sceneId && scene.HouseholdId == householdId,
                cancellationToken);
    }

    public async Task AddAsync(Scene scene, CancellationToken cancellationToken = default)
    {
        db.Scenes.Add(scene);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task SaveAsync(CancellationToken cancellationToken = default)
    {
        return db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Scene scene, CancellationToken cancellationToken = default)
    {
        db.Scenes.Remove(scene);
        await db.SaveChangesAsync(cancellationToken);
    }

    //
    //  Helpers
    //

    private IQueryable<Scene> WithDevices()
    {
        return db.Scenes.Include(scene => scene.Devices.OrderBy(device => device.Position));
    }
}
