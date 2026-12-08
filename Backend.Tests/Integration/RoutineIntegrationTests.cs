/**
 * Integration tests for the routine routes (ROU-01 to ROU-09).
 *
 * Real EF Core on SQLite: children, JSON run results, cascades on
 * device deletion (APP-06) and the scheduled occurrence claim (ROU-04).
 */

//
//  Imports
//

namespace Backend.Tests.Integration;

using Backend.DAL.Interfaces;

using Microsoft.Extensions.DependencyInjection;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

//
//  Class
//

[Collection("Integration")]
public class RoutineIntegrationTests
{
    //
    //  Properties
    //

    // Seeded "Ampoule connectée blanche" and "Capteur température et humidité".
    private const string LampId = "8f1f5c2e-0001-4a6b-9c1d-000000000001";
    private const string SensorId = "8f1f5c2e-0001-4a6b-9c1d-000000000004";

    private readonly AlfredWebApplicationFactory factory;
    private readonly HttpClient client;

    //
    //  Constructor
    //

    public RoutineIntegrationTests(AlfredWebApplicationFactory factory)
    {
        this.factory = factory;
        this.client = factory.CreateClient();
    }

    //
    //  Methods
    //

    [Fact]
    public async Task Routine_FullLifecycle_ShouldWork()
    {
        Home home = await this.CreateHomeAsync();
        string routines = $"/api/households/{home.Id}/routines";

        // ROU-01 + ROU-09: when 07:30 on weekdays, if lamp is on, then turn it off.
        HttpResponseMessage created = await this.SendAsync(HttpMethod.Post, routines, home.Admin, new
        {
            name = "Réveil",
            trigger = new { type = "Schedule", time = "07:30", days = new[] { "Monday", "Friday" } },
            conditions = new object[]
            {
                new { type = "DeviceValue", deviceId = home.LampId, readingKey = "power", @operator = "Equals", value = "on" }
            },
            actions = new[] { new { deviceId = home.LampId, power = false } }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid routineId;
        using (JsonDocument doc = await ReadJsonAsync(created))
        {
            routineId = doc.RootElement.GetProperty("id").GetGuid();
            JsonElement trigger = doc.RootElement.GetProperty("trigger");
            Assert.Equal("Schedule", trigger.GetProperty("type").GetString());
            Assert.Equal("07:30", trigger.GetProperty("time").GetString());
            Assert.Equal(2, trigger.GetProperty("days").GetArrayLength());
            Assert.Equal("Lampe", doc.RootElement.GetProperty("actions")[0].GetProperty("deviceName").GetString());
        }

        // ROU-02: a member lists it with its trigger and number of actions.
        using (JsonDocument list = await ReadJsonAsync(await this.SendAsync(HttpMethod.Get, routines, home.Member)))
        {
            JsonElement routine = Assert.Single(list.RootElement.EnumerateArray());
            Assert.Equal(1, routine.GetProperty("actionCount").GetInt32());
        }

        // ROU-03: a member runs it; the lamp is turned off.
        HttpResponseMessage run = await this.SendAsync(HttpMethod.Post, $"{routines}/{routineId}/run", home.Member);
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);
        using (JsonDocument result = await ReadJsonAsync(run))
        {
            Assert.Equal("Success", result.RootElement.GetProperty("status").GetString());
            Assert.True(result.RootElement.GetProperty("results")[0].GetProperty("success").GetBoolean());
        }
        Assert.Equal("off", await this.LampPowerAsync(home));

        // ROU-09: second run, the lamp is off so the condition fails.
        using (JsonDocument again = await ReadJsonAsync(
            await this.SendAsync(HttpMethod.Post, $"{routines}/{routineId}/run", home.Member)))
        {
            Assert.Equal("ConditionsNotMet", again.RootElement.GetProperty("status").GetString());
        }

        // ROU-08: both runs in the history, most recent first, manual origin.
        using (JsonDocument history = await ReadJsonAsync(
            await this.SendAsync(HttpMethod.Get, $"{routines}/{routineId}/runs", home.Member)))
        {
            Assert.Equal(2, history.RootElement.GetArrayLength());
            Assert.Equal("ConditionsNotMet", history.RootElement[0].GetProperty("status").GetString());
            Assert.Equal("Manual", history.RootElement[1].GetProperty("origin").GetString());
        }

        // ROU-06: disable.
        using (JsonDocument disabled = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Patch, $"{routines}/{routineId}/status", home.Admin, new { isEnabled = false })))
        {
            Assert.False(disabled.RootElement.GetProperty("isEnabled").GetBoolean());
        }

        // ROU-05: edit into a manual routine with two actions, then delete.
        HttpResponseMessage updated = await this.SendAsync(HttpMethod.Put, $"{routines}/{routineId}", home.Admin, new
        {
            name = "Tout allumer",
            isEnabled = true,
            trigger = new { type = "Manual" },
            actions = new object[]
            {
                new { deviceId = home.LampId, power = true },
                new { deviceId = home.LampId, brightness = 40 }
            }
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using (JsonDocument doc = await ReadJsonAsync(updated))
        {
            Assert.Equal(2, doc.RootElement.GetProperty("actionCount").GetInt32());
            Assert.Equal(0, doc.RootElement.GetProperty("conditions").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("trigger").GetProperty("time").ValueKind);
        }

        HttpResponseMessage deleted = await this.SendAsync(HttpMethod.Delete, $"{routines}/{routineId}", home.Admin);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task AdminRoutes_AsMember_ShouldReturn403()
    {
        Home home = await this.CreateHomeAsync();
        string routines = $"/api/households/{home.Id}/routines";
        Guid routineId = await this.CreateManualRoutineAsync(home);

        HttpResponseMessage create = await this.SendAsync(HttpMethod.Post, routines, home.Member, ManualBody(home));
        HttpResponseMessage update = await this.SendAsync(HttpMethod.Put, $"{routines}/{routineId}", home.Member, ManualBody(home));
        HttpResponseMessage status = await this.SendAsync(
            HttpMethod.Patch, $"{routines}/{routineId}/status", home.Member, new { isEnabled = false });
        HttpResponseMessage delete = await this.SendAsync(HttpMethod.Delete, $"{routines}/{routineId}", home.Member);

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, status.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task Routines_AsStranger_ShouldReturn404()
    {
        Home home = await this.CreateHomeAsync();
        string stranger = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Get, $"/api/households/{home.Id}/routines", stranger);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("no-action")]
    [InlineData("bad-time")]
    [InlineData("bad-trigger")]
    [InlineData("threshold-missing-value")]
    [InlineData("brightness-out-of-range")]
    public async Task Create_WithInvalidDefinition_ShouldReturn400(string invalid)
    {
        Home home = await this.CreateHomeAsync();
        object body = invalid switch
        {
            "no-action" => new { name = "R", trigger = new { type = "Manual" }, actions = Array.Empty<object>() },
            "bad-time" => new { name = "R", trigger = new { type = "Schedule", time = "25:00" }, actions = Actions(home) },
            "bad-trigger" => new { name = "R", trigger = new { type = "Sometimes" }, actions = Actions(home) },
            "threshold-missing-value" => new
            {
                name = "R",
                trigger = new { type = "SensorThreshold", deviceId = home.SensorId, readingKey = "temperature", @operator = "Above" },
                actions = Actions(home)
            },
            _ => new { name = "R", trigger = new { type = "Manual" }, actions = new[] { new { deviceId = home.LampId, brightness = 150 } } }
        };

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/routines", home.Admin, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ThresholdRoutine_ShouldBeSavedWithItsSensor()
    {
        Home home = await this.CreateHomeAsync();

        HttpResponseMessage created = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/routines", home.Admin, new
            {
                name = "Trop chaud",
                trigger = new { type = "SensorThreshold", deviceId = home.SensorId, readingKey = "Temperature", @operator = "Above", value = 26.5 },
                conditions = new object[] { new { type = "TimeWindow", from = "08:00", to = "20:00" } },
                actions = Actions(home)
            });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using JsonDocument doc = await ReadJsonAsync(created);
        JsonElement trigger = doc.RootElement.GetProperty("trigger");
        Assert.Equal("Capteur", trigger.GetProperty("deviceName").GetString());
        Assert.Equal("temperature", trigger.GetProperty("readingKey").GetString());
        Assert.Equal(26.5, trigger.GetProperty("value").GetDouble());
        Assert.Equal("08:00", doc.RootElement.GetProperty("conditions")[0].GetProperty("from").GetString());
    }

    [Fact]
    public async Task DeletingADevice_ShouldRemoveItFromTheRoutines()
    {
        Home home = await this.CreateHomeAsync();
        Guid routineId = await this.CreateManualRoutineAsync(home);

        HttpResponseMessage delete = await this.SendAsync(
            HttpMethod.Delete, $"/api/households/{home.Id}/devices/{home.LampId}", home.Admin);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        // APP-06: the action is gone; running reports it clearly.
        using JsonDocument run = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/routines/{routineId}/run", home.Admin));
        Assert.Equal("Failure", run.RootElement.GetProperty("status").GetString());
        Assert.Equal("Cette routine n'a plus aucune action.", run.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task ScheduledOccurrence_ShouldBeClaimedOnlyOnce()
    {
        Home home = await this.CreateHomeAsync();
        Guid routineId = await this.CreateManualRoutineAsync(home);
        var occurrence = new DateTime(2026, 12, 8, 6, 30, 0, DateTimeKind.Utc);

        using IServiceScope scope = this.factory.Services.CreateScope();
        IRoutineRepository repository = scope.ServiceProvider.GetRequiredService<IRoutineRepository>();

        Assert.True(await repository.TryClaimOccurrenceAsync(routineId, occurrence));
        Assert.False(await repository.TryClaimOccurrenceAsync(routineId, occurrence));
        Assert.True(await repository.TryClaimOccurrenceAsync(routineId, occurrence.AddDays(1)));
    }

    //
    //  Helpers
    //

    private sealed record Home(Guid Id, string Admin, string Member, Guid LampId, Guid SensorId);

    private static object[] Actions(Home home) => [new { deviceId = home.LampId, power = false }];

    private static object ManualBody(Home home) =>
        new { name = "Tout éteindre", trigger = new { type = "Manual" }, actions = Actions(home) };

    private async Task<Guid> CreateManualRoutineAsync(Home home)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{home.Id}/routines", home.Admin, ManualBody(home));
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<string?> LampPowerAsync(Home home)
    {
        using JsonDocument doc = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/households/{home.Id}/devices/{home.LampId}", home.Admin));
        return doc.RootElement.GetProperty("readings").EnumerateArray()
            .Where(reading => reading.GetProperty("key").GetString() == "power")
            .Select(reading => reading.GetProperty("value").GetString())
            .FirstOrDefault();
    }

    // Admin + member + a lamp and a sensor.
    private async Task<Home> CreateHomeAsync()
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

        Guid lamp = await this.ConnectAsync(admin, householdId, LampId, "Lampe");
        Guid sensor = await this.ConnectAsync(admin, householdId, SensorId, "Capteur");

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

        return new Home(householdId, admin, member, lamp, sensor);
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
                email = $"routine-{Guid.NewGuid():N}@example.com",
                password = "Password1!"
            });
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("access_token").GetString()!;
    }
}
