/**
 * Integration tests for the scene routes (ROU-10).
 *
 * Real EF Core on SQLite and the simulated lights: a scene really
 * changes the color of every light at once.
 */

//
//  Imports
//

namespace Backend.Tests.Integration;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

//
//  Class
//

[Collection("Integration")]
public class SceneIntegrationTests
{
    //
    //  Properties
    //

    // Seeded "Ampoule couleur RGB" and "Volet roulant motorisé".
    private const string ColorLampId = "8f1f5c2e-0001-4a6b-9c1d-000000000002";
    private const string ShutterId = "8f1f5c2e-0001-4a6b-9c1d-000000000003";

    private readonly HttpClient client;

    //
    //  Constructor
    //

    public SceneIntegrationTests(AlfredWebApplicationFactory factory)
    {
        this.client = factory.CreateClient();
    }

    //
    //  Methods
    //

    [Fact]
    public async Task LineGradient_PreviewCreateApply_ShouldColorEveryLight()
    {
        Home home = await this.CreateHomeAsync(lights: 3);
        string scenes = $"/api/households/{home.Id}/scenes";
        var body = new
        {
            name = "Coucher de soleil",
            layout = "Line",
            effect = "Gradient",
            primaryColor = "#ff0000",
            secondaryColor = "#0000ff",
            brightness = 70,
            deviceIds = home.Lights
        };

        // Preview: nothing saved, colors computed by the backend.
        using (JsonDocument preview = await ReadJsonAsync(await this.SendAsync(HttpMethod.Post, $"{scenes}/preview", home.Admin, body)))
        {
            Assert.Equal(
                ["#FF0000", "#800080", "#0000FF"],
                preview.RootElement.GetProperty("cells").EnumerateArray().Select(cell => cell.GetProperty("color").GetString()));
        }

        HttpResponseMessage created = await this.SendAsync(HttpMethod.Post, scenes, home.Admin, body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid sceneId;
        using (JsonDocument doc = await ReadJsonAsync(created))
        {
            sceneId = doc.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(3, doc.RootElement.GetProperty("columns").GetInt32());
        }

        // A member applies it: every light gets its color.
        HttpResponseMessage applied = await this.SendAsync(HttpMethod.Post, $"{scenes}/{sceneId}/apply", home.Member);
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        using (JsonDocument result = await ReadJsonAsync(applied))
        {
            Assert.All(result.RootElement.GetProperty("results").EnumerateArray(),
                item => Assert.True(item.GetProperty("success").GetBoolean()));
        }

        Assert.Equal("#FF0000", await this.ReadingAsync(home, home.Lights[0], "color"));
        Assert.Equal("#800080", await this.ReadingAsync(home, home.Lights[1], "color"));
        Assert.Equal("#0000FF", await this.ReadingAsync(home, home.Lights[2], "color"));
        Assert.Equal("70", await this.ReadingAsync(home, home.Lights[2], "brightness"));
    }

    [Fact]
    public async Task GridCheckerboard_ShouldBeSavedRowByRow()
    {
        Home home = await this.CreateHomeAsync(lights: 4);

        HttpResponseMessage created = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/scenes", home.Admin, new
            {
                name = "Damier",
                layout = "Grid",
                columns = 2,
                effect = "Alternate",
                primaryColor = "#FFFFFF",
                secondaryColor = "#000000",
                brightness = 50,
                deviceIds = home.Lights
            });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using JsonDocument doc = await ReadJsonAsync(created);
        JsonElement[] cells = doc.RootElement.GetProperty("cells").EnumerateArray().ToArray();
        Assert.Equal(1, cells[3].GetProperty("row").GetInt32());
        Assert.Equal(1, cells[3].GetProperty("column").GetInt32());
        Assert.Equal(["#FFFFFF", "#000000", "#000000", "#FFFFFF"], cells.Select(cell => cell.GetProperty("color").GetString()));
    }

    [Fact]
    public async Task AdminRoutes_AsMember_ShouldReturn403()
    {
        Home home = await this.CreateHomeAsync(lights: 2);
        string scenes = $"/api/households/{home.Id}/scenes";
        Guid sceneId = await this.CreateSolidSceneAsync(home);
        object body = SolidBody(home);

        HttpResponseMessage create = await this.SendAsync(HttpMethod.Post, scenes, home.Member, body);
        HttpResponseMessage update = await this.SendAsync(HttpMethod.Put, $"{scenes}/{sceneId}", home.Member, body);
        HttpResponseMessage delete = await this.SendAsync(HttpMethod.Delete, $"{scenes}/{sceneId}", home.Member);

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Theory]
    [InlineData("one-light")]
    [InlineData("not-a-light")]
    [InlineData("radial-line")]
    [InlineData("bad-layout")]
    [InlineData("bad-color")]
    public async Task Create_WithInvalidScene_ShouldReturn400(string invalid)
    {
        Home home = await this.CreateHomeAsync(lights: 2);
        Guid shutter = await this.ConnectAsync(home.Admin, home.Id, ShutterId, "Volet");
        object body = invalid switch
        {
            "one-light" => new { name = "S", layout = "Line", effect = "Solid", primaryColor = "#FFFFFF", deviceIds = new[] { home.Lights[0] } },
            "not-a-light" => new { name = "S", layout = "Line", effect = "Solid", primaryColor = "#FFFFFF", deviceIds = new[] { home.Lights[0], shutter } },
            "radial-line" => new { name = "S", layout = "Line", effect = "Radial", primaryColor = "#FFFFFF", deviceIds = home.Lights },
            "bad-layout" => new { name = "S", layout = "Cube", effect = "Solid", primaryColor = "#FFFFFF", deviceIds = home.Lights },
            _ => new { name = "S", layout = "Line", effect = "Solid", primaryColor = "rouge", deviceIds = home.Lights }
        };

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/scenes", home.Admin, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeletingALight_ShouldRemoveItFromTheScene()
    {
        Home home = await this.CreateHomeAsync(lights: 3);
        Guid sceneId = await this.CreateSolidSceneAsync(home);

        (await this.SendAsync(HttpMethod.Delete, $"/api/households/{home.Id}/devices/{home.Lights[0]}", home.Admin))
            .EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/households/{home.Id}/scenes/{sceneId}", home.Member));
        Assert.Equal(2, doc.RootElement.GetProperty("cells").GetArrayLength());
    }

    [Fact]
    public async Task Scenes_AsStranger_ShouldReturn404()
    {
        Home home = await this.CreateHomeAsync(lights: 2);
        string stranger = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Get, $"/api/households/{home.Id}/scenes", stranger);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    //
    //  Helpers
    //

    private sealed record Home(Guid Id, string Admin, string Member, Guid[] Lights);

    private static object SolidBody(Home home) => new
    {
        name = "Lumière douce",
        layout = "Line",
        effect = "Solid",
        primaryColor = "#FFD7A0",
        brightness = 40,
        deviceIds = home.Lights
    };

    private async Task<Guid> CreateSolidSceneAsync(Home home)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/scenes", home.Admin, SolidBody(home));
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<string?> ReadingAsync(Home home, Guid deviceId, string key)
    {
        using JsonDocument doc = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/households/{home.Id}/devices/{deviceId}", home.Admin));
        return doc.RootElement.GetProperty("readings").EnumerateArray()
            .Where(reading => reading.GetProperty("key").GetString() == key)
            .Select(reading => reading.GetProperty("value").GetString())
            .FirstOrDefault();
    }

    // Admin + member + N color lights.
    private async Task<Home> CreateHomeAsync(int lights)
    {
        string admin = await this.RegisterAsync();
        HttpResponseMessage household = await this.SendAsync(
            HttpMethod.Post, "/api/households", admin, new { name = "Maison" });
        household.EnsureSuccessStatusCode();
        Guid householdId;
        using (JsonDocument doc = await ReadJsonAsync(household))
        {
            householdId = doc.RootElement.GetProperty("id").GetGuid();
        }

        var ids = new Guid[lights];
        for (int i = 0; i < lights; i++)
        {
            ids[i] = await this.ConnectAsync(admin, householdId, ColorLampId, $"LED {i + 1}");
        }

        string member = await this.RegisterAsync();
        HttpResponseMessage code = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{householdId}/invitation-code", admin);
        code.EnsureSuccessStatusCode();
        string invitation;
        using (JsonDocument doc = await ReadJsonAsync(code))
        {
            invitation = doc.RootElement.GetProperty("invitationCode").GetString()!;
        }
        (await this.SendAsync(
            HttpMethod.Post, "/api/households/memberships", member, new { invitationCode = invitation }))
            .EnsureSuccessStatusCode();

        return new Home(householdId, admin, member, ids);
    }

    private async Task<Guid> ConnectAsync(string token, Guid householdId, string catalogId, string name)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices",
            token,
            new { compatibleDeviceId = catalogId, name });
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string token,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await this.client.SendAsync(request);
    }

    private async Task<string> RegisterAsync()
    {
        HttpResponseMessage response = await this.client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                username = $"user{Guid.NewGuid():N}"[..20],
                email = $"scene-{Guid.NewGuid():N}@example.com",
                password = "Password1!"
            });
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("access_token").GetString()!;
    }
}
