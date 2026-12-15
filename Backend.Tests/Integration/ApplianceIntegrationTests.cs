/**
 * Integration tests for the household appliances (EVO-03) through the
 * existing routes: catalog, commands and routines.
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
public class ApplianceIntegrationTests
{
    //
    //  Properties
    //

    // Seeded appliances (Database.cs).
    private const string FridgeId = "8f1f5c2e-0001-4a6b-9c1d-000000000008";
    private const string WasherId = "8f1f5c2e-0001-4a6b-9c1d-000000000009";
    private const string DishwasherId = "8f1f5c2e-0001-4a6b-9c1d-00000000000a";

    private readonly HttpClient client;

    //
    //  Constructor
    //

    public ApplianceIntegrationTests(AlfredWebApplicationFactory factory)
    {
        this.client = factory.CreateClient();
    }

    //
    //  Methods
    //

    [Fact]
    public async Task Catalog_ShouldOfferTheAppliancesWithTheirPrograms()
    {
        string token = await this.RegisterAsync();

        using JsonDocument catalog = await ReadJsonAsync(
            await this.SendAsync(HttpMethod.Get, "/api/devices/catalog", token));
        JsonElement washer = catalog.RootElement.EnumerateArray()
            .Single(entry => entry.GetProperty("id").GetString() == WasherId);

        Assert.Equal("WashingMachine", washer.GetProperty("type").GetString());
        Assert.Contains(washer.GetProperty("programs").EnumerateArray(),
            program => program.GetProperty("name").GetString() == "Rapide 15'"
                && program.GetProperty("minutes").GetInt32() == 15);
        Assert.Contains(catalog.RootElement.EnumerateArray(),
            entry => entry.GetProperty("type").GetString() == "Fridge");
    }

    [Fact]
    public async Task WashingMachine_CycleCommands_ShouldFollowTheMachineState()
    {
        Home home = await this.CreateHomeAsync();
        Guid washer = await this.ConnectAsync(home, WasherId, "Lave-linge");
        string commands = $"/api/households/{home.Id}/devices/{washer}/commands";

        HttpResponseMessage start = await this.SendAsync(HttpMethod.Post, commands, home.Token,
            new { cycle = "start", program = "rapide 15'" });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.Equal("running", await ReadingAsync(start, "cycle"));

        HttpResponseMessage twice = await this.SendAsync(HttpMethod.Post, commands, home.Token,
            new { cycle = "Start", program = "Délicat" });
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);

        HttpResponseMessage pause = await this.SendAsync(HttpMethod.Post, commands, home.Token, new { cycle = "Pause" });
        Assert.Equal("paused", await ReadingAsync(pause, "cycle"));

        HttpResponseMessage stop = await this.SendAsync(HttpMethod.Post, commands, home.Token, new { cycle = "Stop" });
        Assert.Equal("idle", await ReadingAsync(stop, "cycle"));
    }

    [Theory]
    [InlineData("""{"cycle":"Spin"}""")]
    [InlineData("""{"cycle":"Start","program":"Turbo"}""")]
    [InlineData("""{"brightness":50}""")]
    public async Task WashingMachine_InvalidCommand_ShouldReturn400(string body)
    {
        Home home = await this.CreateHomeAsync();
        Guid washer = await this.ConnectAsync(home, WasherId, "Lave-linge");

        using var request = new HttpRequestMessage(
            HttpMethod.Post, $"/api/households/{home.Id}/devices/{washer}/commands");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", home.Token);
        request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        HttpResponseMessage response = await this.client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Fridge_Target_ShouldBeBounded()
    {
        Home home = await this.CreateHomeAsync();
        Guid fridge = await this.ConnectAsync(home, FridgeId, "Frigo");
        string commands = $"/api/households/{home.Id}/devices/{fridge}/commands";

        HttpResponseMessage ok = await this.SendAsync(HttpMethod.Post, commands, home.Token, new { target = 6 });
        Assert.Equal("6", await ReadingAsync(ok, "target"));

        HttpResponseMessage tooWarm = await this.SendAsync(HttpMethod.Post, commands, home.Token, new { target = 12 });
        Assert.Equal(HttpStatusCode.BadRequest, tooWarm.StatusCode);
    }

    [Fact]
    public async Task Routine_ShouldScheduleTheStartOfAMachine()
    {
        Home home = await this.CreateHomeAsync();
        Guid dishwasher = await this.ConnectAsync(home, DishwasherId, "Lave-vaisselle");
        string routines = $"/api/households/{home.Id}/routines";

        // "Off-peak start": every night at 23:30, start the Eco program.
        HttpResponseMessage created = await this.SendAsync(HttpMethod.Post, routines, home.Token, new
        {
            name = "Lave-vaisselle en heures creuses",
            trigger = new { type = "Schedule", time = "23:30" },
            actions = new[] { new { deviceId = dishwasher, cycle = "Start", program = "eco" } }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid routineId;
        using (JsonDocument doc = await ReadJsonAsync(created))
        {
            routineId = doc.RootElement.GetProperty("id").GetGuid();
            JsonElement action = doc.RootElement.GetProperty("actions")[0];
            Assert.Equal("Start", action.GetProperty("cycle").GetString());
            Assert.Equal("Eco", action.GetProperty("program").GetString());
        }

        // Run it now: the dishwasher starts.
        using (JsonDocument run = await ReadJsonAsync(
            await this.SendAsync(HttpMethod.Post, $"{routines}/{routineId}/run", home.Token)))
        {
            Assert.Equal("Success", run.RootElement.GetProperty("status").GetString());
            Assert.Equal("programme « Eco » lancé", run.RootElement.GetProperty("results")[0].GetProperty("message").GetString());
        }

        using JsonDocument device = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/households/{home.Id}/devices/{dishwasher}", home.Token));
        Assert.Contains(device.RootElement.GetProperty("readings").EnumerateArray(),
            reading => reading.GetProperty("key").GetString() == "cycle"
                && reading.GetProperty("value").GetString() == "running");
    }

    [Fact]
    public async Task Routine_WithAProgramTheMachineDoesNotHave_ShouldReturn400()
    {
        Home home = await this.CreateHomeAsync();
        Guid washer = await this.ConnectAsync(home, WasherId, "Lave-linge");

        HttpResponseMessage response = await this.SendAsync(HttpMethod.Post, $"/api/households/{home.Id}/routines", home.Token, new
        {
            name = "Lavage",
            trigger = new { type = "Manual" },
            actions = new[] { new { deviceId = washer, cycle = "Start", program = "Eco" } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Routine_TriggeredWhenTheMachineFinishes_ShouldBeAccepted()
    {
        Home home = await this.CreateHomeAsync();
        Guid washer = await this.ConnectAsync(home, WasherId, "Lave-linge");
        Guid fridge = await this.ConnectAsync(home, FridgeId, "Frigo");

        // "remaining" drops below 1 minute when the cycle ends (ROU-07 crossing).
        HttpResponseMessage response = await this.SendAsync(HttpMethod.Post, $"/api/households/{home.Id}/routines", home.Token, new
        {
            name = "Fin de lessive",
            trigger = new { type = "SensorThreshold", deviceId = washer, readingKey = "remaining", @operator = "Below", value = 1 },
            actions = new[] { new { deviceId = fridge, target = 4 } }
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    //
    //  Helpers
    //

    private sealed record Home(Guid Id, string Token);

    private static async Task<string?> ReadingAsync(HttpResponseMessage response, string key)
    {
        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("readings").EnumerateArray()
            .Where(reading => reading.GetProperty("key").GetString() == key)
            .Select(reading => reading.GetProperty("value").GetString())
            .FirstOrDefault();
    }

    private async Task<Home> CreateHomeAsync()
    {
        string token = await this.RegisterAsync();
        HttpResponseMessage household = await this.SendAsync(HttpMethod.Post, "/api/households", token, new { name = "Maison" });
        household.EnsureSuccessStatusCode();
        using JsonDocument doc = await ReadJsonAsync(household);
        return new Home(doc.RootElement.GetProperty("id").GetGuid(), token);
    }

    private async Task<Guid> ConnectAsync(Home home, string catalogId, string name)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/devices", home.Token,
            new { compatibleDeviceId = catalogId, name });
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, object? body = null)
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
        HttpResponseMessage response = await this.client.PostAsJsonAsync("/api/auth/register", new
        {
            username = $"user{Guid.NewGuid():N}"[..20],
            email = $"appliance-{Guid.NewGuid():N}@example.com",
            password = "Password1!"
        });
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("access_token").GetString()!;
    }
}
