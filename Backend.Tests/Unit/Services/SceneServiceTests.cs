/**
 * Unit tests for ScenePattern and SceneService (ROU-10).
 *
 * The pattern is pure: positions -> colors -> commands. The service
 * checks access rules, validation and the coordinated application.
 */

//
//  Imports
//

namespace Backend.Tests.Unit.Services;

using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Moq;

//
//  Class
//

public class SceneServiceTests
{
    //
    //  Properties
    //

    private readonly Mock<ISceneRepository> scenes = new();
    private readonly Mock<IHouseholdRepository> households = new();
    private readonly Mock<IDeviceRepository> devices = new();
    private readonly Mock<IDeviceService> deviceService = new();

    private readonly Guid householdId = Guid.NewGuid();
    private readonly Guid userId = Guid.NewGuid();
    private readonly List<DeviceDetails> lights = [];

    //
    //  Constructor
    //

    public SceneServiceTests()
    {
        this.devices
            .Setup(r => r.GetDetailsByHouseholdAsync(this.householdId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => this.lights);
        this.deviceService
            .Setup(s => s.ApplyCommandAsync(It.IsAny<DeviceDetails>(), It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeviceState(DeviceStatus.Online, []));
    }

    //
    //  Methods — pattern (1D)
    //

    [Fact]
    public void Pattern_LineGradient_ShouldGoFromFirstToSecondColor()
    {
        List<DeviceDetails> strip = Lights(3, color: true);
        Scene scene = NewScene(SceneLayout.Line, SceneEffect.Gradient, "#FF0000", "#0000FF");

        IReadOnlyList<SceneCell> cells = ScenePattern.Compute(scene, strip);

        Assert.Equal(["#FF0000", "#800080", "#0000FF"], cells.Select(cell => cell.Color));
        Assert.All(cells, cell => Assert.Equal(0, cell.Row));
        Assert.Equal([0, 1, 2], cells.Select(cell => cell.Column));
        Assert.Equal(new DeviceCommand(true, 80, "#800080"), cells[1].Command);
    }

    [Fact]
    public void Pattern_WhiteLights_ShouldFollowTheColorLightness()
    {
        List<DeviceDetails> strip = Lights(2, color: false);
        Scene scene = NewScene(SceneLayout.Line, SceneEffect.Gradient, "#FFFFFF", "#000000");

        IReadOnlyList<SceneCell> cells = ScenePattern.Compute(scene, strip);

        // No color for white lights; the dark end is dimmed but stays on.
        Assert.Equal(new DeviceCommand(true, 80, null), cells[0].Command);
        Assert.Equal(new DeviceCommand(true, 4, null), cells[1].Command);
    }

    [Fact]
    public void Pattern_ZeroBrightness_ShouldTurnEveryLightOff()
    {
        Scene scene = NewScene(SceneLayout.Line, SceneEffect.Solid, "#FF8800", "#FF8800");
        scene.Brightness = 0;

        IReadOnlyList<SceneCell> cells = ScenePattern.Compute(scene, Lights(2, color: true));

        Assert.All(cells, cell => Assert.Equal(new DeviceCommand(Power: false), cell.Command));
    }

    //
    //  Methods — pattern (2D)
    //

    [Fact]
    public void Pattern_GridAlternate_ShouldDrawACheckerboard()
    {
        Scene scene = NewScene(SceneLayout.Grid, SceneEffect.Alternate, "#FFFFFF", "#000000");
        scene.Columns = 2;

        IReadOnlyList<SceneCell> cells = ScenePattern.Compute(scene, Lights(4, color: true));

        Assert.Equal([(0, 0), (0, 1), (1, 0), (1, 1)], cells.Select(cell => (cell.Row, cell.Column)));
        Assert.Equal(["#FFFFFF", "#000000", "#000000", "#FFFFFF"], cells.Select(cell => cell.Color));
    }

    [Fact]
    public void Pattern_GridVerticalGradient_ShouldChangeByRow()
    {
        Scene scene = NewScene(SceneLayout.Grid, SceneEffect.Gradient, "#000000", "#FFFFFF");
        scene.Columns = 2;
        scene.Direction = SceneDirection.Vertical;

        IReadOnlyList<SceneCell> cells = ScenePattern.Compute(scene, Lights(4, color: true));

        Assert.Equal(["#000000", "#000000", "#FFFFFF", "#FFFFFF"], cells.Select(cell => cell.Color));
    }

    [Fact]
    public void Pattern_GridRadial_ShouldGoFromCenterToCorners()
    {
        Scene scene = NewScene(SceneLayout.Grid, SceneEffect.Radial, "#FF0000", "#0000FF");
        scene.Columns = 3;

        IReadOnlyList<SceneCell> cells = ScenePattern.Compute(scene, Lights(9, color: true));

        Assert.Equal("#FF0000", cells[4].Color);
        Assert.All(new[] { 0, 2, 6, 8 }, corner => Assert.Equal("#0000FF", cells[corner].Color));
    }

    //
    //  Methods — service
    //

    [Fact]
    public async Task Create_AsMember_ShouldThrowForbidden()
    {
        this.SetupRole(HouseholdRole.Member);
        this.lights.AddRange(Lights(2, color: true));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            this.Service().CreateSceneAsync(this.userId, this.householdId, this.Definition()));
    }

    [Fact]
    public async Task Create_WithANonLight_ShouldThrowBadRequest()
    {
        this.SetupRole(HouseholdRole.Admin);
        this.lights.AddRange(Lights(2, color: true));
        this.lights[1].Model.Type = DeviceType.Shutter;

        await Assert.ThrowsAsync<BadRequestException>(() =>
            this.Service().CreateSceneAsync(this.userId, this.householdId, this.Definition()));
    }

    [Fact]
    public async Task Create_RadialOnALine_ShouldThrowBadRequest()
    {
        this.SetupRole(HouseholdRole.Admin);
        this.lights.AddRange(Lights(2, color: true));
        Scene definition = this.Definition();
        definition.Effect = SceneEffect.Radial;

        await Assert.ThrowsAsync<BadRequestException>(() =>
            this.Service().CreateSceneAsync(this.userId, this.householdId, definition));
    }

    [Fact]
    public async Task Create_WithALightOfAnotherHousehold_ShouldThrowNotFound()
    {
        this.SetupRole(HouseholdRole.Admin);
        this.lights.AddRange(Lights(2, color: true));
        Scene definition = this.Definition();
        definition.Devices[1].DeviceId = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            this.Service().CreateSceneAsync(this.userId, this.householdId, definition));
    }

    [Fact]
    public async Task Apply_AsMember_ShouldSendEveryCommandAndReportEachLight()
    {
        this.SetupRole(HouseholdRole.Member);
        this.lights.AddRange(Lights(3, color: true));
        Scene scene = this.StoredScene();
        this.deviceService
            .Setup(s => s.ApplyCommandAsync(this.lights[1], It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConflictException("« Lumière 1 » est hors ligne."));

        SceneApplyResult result = await this.Service().ApplyAsync(this.userId, this.householdId, scene.Id);

        Assert.Equal(3, result.Results.Count);
        Assert.Equal([true, false, true], result.Results.Select(item => item.Success));
        Assert.Equal("« Lumière 1 » est hors ligne.", result.Results[1].Message);
        this.deviceService.Verify(
            s => s.ApplyCommandAsync(It.IsAny<DeviceDetails>(), It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()),
            Times.Exactly(3));
    }

    [Fact]
    public async Task Apply_ShouldStartAllCommandsBeforeAnyFinishes()
    {
        this.SetupRole(HouseholdRole.Member);
        this.lights.AddRange(Lights(3, color: true));
        Scene scene = this.StoredScene();
        var started = 0;
        var gate = new TaskCompletionSource<DeviceState>();
        this.deviceService
            .Setup(s => s.ApplyCommandAsync(It.IsAny<DeviceDetails>(), It.IsAny<DeviceCommand>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                // Every light is reached while none has finished: coordinated.
                if (Interlocked.Increment(ref started) == 3)
                {
                    gate.SetResult(new DeviceState(DeviceStatus.Online, []));
                }
                return gate.Task;
            });

        SceneApplyResult result = await this.Service()
            .ApplyAsync(this.userId, this.householdId, scene.Id)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.All(result.Results, item => Assert.True(item.Success));
    }

    [Fact]
    public async Task Apply_WhenAllLightsWereDeleted_ShouldThrowConflict()
    {
        this.SetupRole(HouseholdRole.Member);
        this.lights.AddRange(Lights(2, color: true));
        Scene scene = this.StoredScene();
        this.lights.Clear();

        await Assert.ThrowsAsync<ConflictException>(() =>
            this.Service().ApplyAsync(this.userId, this.householdId, scene.Id));
    }

    //
    //  Helpers
    //

    private SceneService Service() => new(
        this.scenes.Object,
        this.households.Object,
        this.devices.Object,
        this.deviceService.Object,
        TimeProvider.System);

    private Scene Definition()
    {
        Scene scene = NewScene(SceneLayout.Line, SceneEffect.Gradient, "#FF0000", "#0000FF");
        scene.Name = "Coucher de soleil";
        scene.Devices = this.lights.Select(light => new SceneDevice { DeviceId = light.Device.Id }).ToList();
        return scene;
    }

    private Scene StoredScene()
    {
        Scene scene = this.Definition();
        scene.Id = Guid.NewGuid();
        scene.HouseholdId = this.householdId;
        for (int i = 0; i < scene.Devices.Count; i++)
        {
            scene.Devices[i].Position = i;
        }
        this.scenes
            .Setup(r => r.GetAsync(this.householdId, scene.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(scene);
        return scene;
    }

    private void SetupRole(HouseholdRole role)
    {
        this.households
            .Setup(r => r.GetMemberAsync(this.householdId, this.userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdMember { HouseholdId = this.householdId, UserId = this.userId, Role = role });
    }

    private static Scene NewScene(SceneLayout layout, SceneEffect effect, string first, string second) => new()
    {
        Layout = layout,
        Effect = effect,
        PrimaryColor = first,
        SecondaryColor = second,
        Brightness = 80,
        Columns = 1
    };

    private static List<DeviceDetails> Lights(int count, bool color)
    {
        return Enumerable.Range(0, count).Select(index => new DeviceDetails
        {
            Device = new Device { Id = Guid.NewGuid(), Name = $"Lumière {index}" },
            Model = new CompatibleDevice { Type = DeviceType.Light, SupportsColor = color }
        }).ToList();
    }
}
