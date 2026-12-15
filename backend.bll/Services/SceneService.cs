/**
 * Service for the scenes of a household (ROU-10).
 *
 * A scene puts several lights in a line (1D) or a grid (2D) and gives
 * each one a color from a pattern (see ScenePattern). Applying it
 * sends all the commands at the same time and reports one result per
 * light: an offline light fails alone, the others still change.
 *
 * Access rules, like the routines: non-member -> 404; members list,
 * preview and apply; admins create, edit and delete (403 otherwise).
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

namespace Backend.BLL.Services;

//
//  Class
//

public class SceneService(
    ISceneRepository sceneRepository,
    IHouseholdRepository householdRepository,
    IDeviceRepository deviceRepository,
    IDeviceService deviceService,
    TimeProvider timeProvider,
    ISupervisionLogger? supervisionLogger = null
) : ISceneService
{
    //
    //  Properties
    //

    private const int MinLights = 2;
    private const int MaxLights = 64;
    private const int MaxColumns = 16;

    //
    //  Methods — reading
    //

    public async Task<List<SceneView>> GetScenesAsync(
        Guid userId,
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);

        Dictionary<Guid, DeviceDetails> devices = await this.DevicesAsync(householdId, cancellationToken);
        List<Scene> scenes = await sceneRepository.GetByHouseholdAsync(householdId, cancellationToken);

        return scenes.Select(scene => View(scene, devices)).ToList();
    }

    public async Task<SceneView> GetSceneAsync(
        Guid userId,
        Guid householdId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        Scene scene = await this.GetSceneOrThrowAsync(householdId, sceneId, cancellationToken);

        return View(scene, await this.DevicesAsync(householdId, cancellationToken));
    }

    public async Task<SceneView> PreviewAsync(
        Guid userId,
        Guid householdId,
        Scene definition,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        Dictionary<Guid, DeviceDetails> devices = await this.DevicesAsync(householdId, cancellationToken);

        Validate(definition, devices);
        var scene = new Scene { HouseholdId = householdId };
        ApplyDefinition(scene, definition);

        return View(scene, devices);
    }

    //
    //  Methods — applying
    //

    public async Task<SceneApplyResult> ApplyAsync(
        Guid userId,
        Guid householdId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        Scene scene = await this.GetSceneOrThrowAsync(householdId, sceneId, cancellationToken);
        Dictionary<Guid, DeviceDetails> devices = await this.DevicesAsync(householdId, cancellationToken);
        SceneView view = View(scene, devices);

        if (view.Cells.Count == 0)
        {
            throw new ConflictException("Cette scène n'a plus aucune lumière.");
        }

        DateTime appliedAt = timeProvider.GetUtcNow().UtcDateTime;

        // Coordinated: every command leaves at once, nothing waits for a
        // slow or offline light. Only the protocol layer is used here.
        SceneCellResult[] results = await Task.WhenAll(view.Cells.Select(async cell =>
        {
            try
            {
                await deviceService.ApplyCommandAsync(devices[cell.DeviceId], cell.Command, cancellationToken);
                return new SceneCellResult(cell, true, Describe(cell.Command));
            }
            catch (AppException ex)
            {
                return new SceneCellResult(cell, false, ex.Message);
            }
        }));

        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Scène « {scene.Name} » exécutée : {results.Count(r => r.Success)} succès sur {results.Length}.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
        return new SceneApplyResult(scene.Id, appliedAt, results);
    }

    //
    //  Methods — editing (admins)
    //

    public async Task<SceneView> CreateSceneAsync(
        Guid userId,
        Guid householdId,
        Scene definition,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId, userId, "Seul un administrateur du foyer peut créer une scène.", cancellationToken);
        Dictionary<Guid, DeviceDetails> devices = await this.DevicesAsync(householdId, cancellationToken);
        Validate(definition, devices);

        var scene = new Scene
        {
            Id = Guid.NewGuid(),
            HouseholdId = householdId,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };
        ApplyDefinition(scene, definition);
        await sceneRepository.AddAsync(scene, cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Scène « {scene.Name} » créée.", userId, householdId, cancellationToken) ?? Task.CompletedTask);

        return View(scene, devices);
    }

    public async Task<SceneView> UpdateSceneAsync(
        Guid userId,
        Guid householdId,
        Guid sceneId,
        Scene definition,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId, userId, "Seul un administrateur du foyer peut modifier une scène.", cancellationToken);
        Scene scene = await this.GetSceneOrThrowAsync(householdId, sceneId, cancellationToken);
        Dictionary<Guid, DeviceDetails> devices = await this.DevicesAsync(householdId, cancellationToken);
        Validate(definition, devices);

        ApplyDefinition(scene, definition);
        await sceneRepository.SaveAsync(cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Scène « {scene.Name} » modifiée.", userId, householdId, cancellationToken) ?? Task.CompletedTask);

        return View(scene, devices);
    }

    public async Task DeleteSceneAsync(
        Guid userId,
        Guid householdId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        await this.GetAdminOrThrowAsync(
            householdId, userId, "Seul un administrateur du foyer peut supprimer une scène.", cancellationToken);
        Scene scene = await this.GetSceneOrThrowAsync(householdId, sceneId, cancellationToken);

        await sceneRepository.DeleteAsync(scene, cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Scène « {scene.Name} » supprimée.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
    }

    //
    //  Helpers
    //

    // 400 for an invalid definition; 404 for a device of another household.
    private static void Validate(Scene definition, Dictionary<Guid, DeviceDetails> devices)
    {
        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            throw new BadRequestException("Le nom de la scène est obligatoire.");
        }

        int count = definition.Devices.Count;
        if (count < MinLights || count > MaxLights)
        {
            throw new BadRequestException(
                $"Une scène synchronise entre {MinLights} et {MaxLights} lumières.");
        }
        if (definition.Devices.Select(device => device.DeviceId).Distinct().Count() != count)
        {
            throw new BadRequestException("Une lumière ne peut apparaître qu'une fois dans une scène.");
        }

        foreach (SceneDevice sceneDevice in definition.Devices)
        {
            if (!devices.TryGetValue(sceneDevice.DeviceId, out DeviceDetails? details))
            {
                throw new NotFoundException("Une lumière de la scène est introuvable dans ce foyer.");
            }
            if (details.Model.Type != DeviceType.Light)
            {
                throw new BadRequestException($"« {details.Device.Name} » n'est pas une lumière.");
            }
        }

        if (definition.Layout == SceneLayout.Grid
            && (definition.Columns < 1 || definition.Columns > MaxColumns || definition.Columns > count))
        {
            throw new BadRequestException(
                $"Une grille a entre 1 et {MaxColumns} colonnes, et pas plus que de lumières.");
        }
        if (definition.Effect == SceneEffect.Radial && definition.Layout != SceneLayout.Grid)
        {
            throw new BadRequestException("L'effet radial demande une disposition en grille (2D).");
        }
    }

    // Lights are replaced; their ids are left empty so EF inserts them.
    private static void ApplyDefinition(Scene scene, Scene definition)
    {
        scene.Name = definition.Name.Trim();
        scene.Layout = definition.Layout;
        scene.Columns = definition.Layout == SceneLayout.Grid ? definition.Columns : definition.Devices.Count;
        scene.Effect = definition.Effect;
        scene.Direction = definition.Direction;
        scene.PrimaryColor = definition.PrimaryColor.ToUpperInvariant();
        scene.SecondaryColor = definition.SecondaryColor.ToUpperInvariant();
        scene.Brightness = definition.Brightness;

        scene.Devices.Clear();
        scene.Devices.AddRange(definition.Devices.Select((device, index) => new SceneDevice
        {
            SceneId = scene.Id,
            DeviceId = device.DeviceId,
            Position = index
        }));
    }

    // Lights still in the household, in position order (deleted ones are gone).
    private static SceneView View(Scene scene, Dictionary<Guid, DeviceDetails> devices)
    {
        List<DeviceDetails> lights = scene.Devices
            .OrderBy(device => device.Position)
            .Where(device => devices.ContainsKey(device.DeviceId))
            .Select(device => devices[device.DeviceId])
            .ToList();

        return new SceneView(scene, ScenePattern.Compute(scene, lights));
    }

    private static string Describe(DeviceCommand command)
    {
        if (command.Power == false)
        {
            return "éteinte";
        }

        return command.Color is string color
            ? $"couleur {color}, luminosité {command.Brightness} %"
            : $"luminosité {command.Brightness} %";
    }

    private async Task<Dictionary<Guid, DeviceDetails>> DevicesAsync(
        Guid householdId,
        CancellationToken cancellationToken)
    {
        return (await deviceRepository.GetDetailsByHouseholdAsync(householdId, cancellationToken))
            .ToDictionary(details => details.Device.Id);
    }

    private async Task<Scene> GetSceneOrThrowAsync(
        Guid householdId,
        Guid sceneId,
        CancellationToken cancellationToken)
    {
        return await sceneRepository.GetAsync(householdId, sceneId, cancellationToken)
            ?? throw new NotFoundException("Scène introuvable.");
    }

    private async Task GetAdminOrThrowAsync(
        Guid householdId,
        Guid userId,
        string forbiddenMessage,
        CancellationToken cancellationToken)
    {
        HouseholdMember member = await this.GetMemberOrThrowAsync(householdId, userId, cancellationToken);
        if (member.Role != HouseholdRole.Admin)
        {
            throw new ForbiddenException(forbiddenMessage);
        }
    }

    private async Task<HouseholdMember> GetMemberOrThrowAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await householdRepository.GetMemberAsync(householdId, userId, cancellationToken)
            ?? throw new NotFoundException("Foyer introuvable.");
    }
}
