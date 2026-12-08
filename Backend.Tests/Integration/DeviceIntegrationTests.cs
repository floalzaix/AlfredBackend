/**
 * Integration tests for the device routes (APP-01 to APP-06,
 * PIE-03/04/06).
 *
 * Runs against the seeded catalog and the simulated protocol.
 */

//
//  Imports
//

namespace Backend.Tests.Integration;

using Backend.DAL;
using Backend.Models;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

//
//  Class
//

[Collection("Integration")]
public class DeviceIntegrationTests
{
    //
    //  Properties
    //

    // Seeded "Ampoule connectée blanche" (Database.cs).
    private const string LampId = "8f1f5c2e-0001-4a6b-9c1d-000000000001";

    // Seeded "Volet roulant motorisé".
    private const string ShutterId = "8f1f5c2e-0001-4a6b-9c1d-000000000003";

    // Seeded "Capteur température et humidité".
    private const string SensorId = "8f1f5c2e-0001-4a6b-9c1d-000000000004";

    private readonly HttpClient client;
    private readonly AlfredWebApplicationFactory factory;

    //
    //  Constructor
    //

    public DeviceIntegrationTests(AlfredWebApplicationFactory factory)
    {
        this.factory = factory;
        this.client = factory.CreateClient();
    }

    [Theory]
    [InlineData("24h", 1)]
    [InlineData("7d", 2)]
    public async Task SensorHistory_ShouldFilterPeriodAndAllowMembers(string period, int expected)
    {
        var admin = await this.RegisterAsync();
        var member = await this.RegisterAsync();
        var household = await this.CreateHouseholdAsync(admin);
        await this.JoinHouseholdAsync(household, admin, member);
        var connected = await this.SendAsync(HttpMethod.Post, $"/api/households/{household}/devices", admin,
            new { compatibleDeviceId = SensorId, name = "History sensor" });
        connected.EnsureSuccessStatusCode();
        using var connectedJson = await ReadJsonAsync(connected);
        var device = connectedJson.RootElement.GetProperty("id").GetGuid();
        var latest = connectedJson.RootElement.GetProperty("readings")[0];
        Assert.False(string.IsNullOrEmpty(latest.GetProperty("unit").GetString()));
        Assert.True(latest.GetProperty("measuredAt").GetDateTime() <= DateTime.UtcNow);
        using (var scope = this.factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            foreach (var age in new[] { -1, 2, 48, 192 })
                db.SensorReadings.Add(new SensorReading
                {
                    Id = Guid.NewGuid(),
                    DeviceId = device,
                    Key = "historytest",
                    Value = age.ToString(),
                    Unit = "°C",
                    MeasuredAt = now.AddHours(-age)
                });
            await db.SaveChangesAsync();
        }
        var response = await this.SendAsync(HttpMethod.Get,
            $"/api/households/{household}/devices/{device}/readings?period={period}", member);
        response.EnsureSuccessStatusCode();
        using var json = await ReadJsonAsync(response);
        var readings = json.RootElement.GetProperty("readings").EnumerateArray().ToArray();
        Assert.Equal(expected, readings.Count(r => r.GetProperty("key").GetString() == "historytest"));
        Assert.Equal(period, json.RootElement.GetProperty("period").GetString());
        var times = readings.Select(r => r.GetProperty("measuredAt").GetDateTime()).ToArray();
        Assert.Equal(times.Order(), times);
    }

    [Fact]
    public async Task SensorHistory_ShouldReturnEmptyPeriodAndRejectInvalidOrUnauthorizedRequests()
    {
        var admin = await this.RegisterAsync();
        var outsider = await this.RegisterAsync();
        var household = await this.CreateHouseholdAsync(admin);
        var response = await this.SendAsync(HttpMethod.Post, $"/api/households/{household}/devices", admin,
            new { compatibleDeviceId = SensorId, name = "Empty sensor" });
        response.EnsureSuccessStatusCode();
        using var created = await ReadJsonAsync(response);
        var device = created.RootElement.GetProperty("id").GetGuid();
        using (var scope = this.factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().SensorReadings
                .Where(r => r.DeviceId == device).ExecuteDeleteAsync();
        var url = $"/api/households/{household}/devices/{device}/readings";
        var empty = await this.SendAsync(HttpMethod.Get, url, admin);
        empty.EnsureSuccessStatusCode();
        using var json = await ReadJsonAsync(empty);
        Assert.Empty(json.RootElement.GetProperty("readings").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await this.SendAsync(HttpMethod.Get, url + "?period=30d", admin)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await this.SendAsync(HttpMethod.Get, url, outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await this.client.GetAsync(url)).StatusCode);
        var lamp = await this.ConnectLampAsync(admin, household, "Not a sensor");
        Assert.Equal(HttpStatusCode.BadRequest, (await this.SendAsync(HttpMethod.Get,
            $"/api/households/{household}/devices/{lamp}/readings", admin)).StatusCode);
        await this.SendAsync(HttpMethod.Delete, $"/api/households/{household}/devices/{device}", admin);
        Assert.Equal(HttpStatusCode.NotFound, (await this.SendAsync(HttpMethod.Get, url, admin)).StatusCode);
    }

    //
    //  Methods
    //

    [Fact]
    public async Task Catalog_ShouldListTypeAndProtocol()
    {
        string token = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(HttpMethod.Get, "/api/devices/catalog", token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument doc = await ReadJsonAsync(response);
        JsonElement lamp = doc.RootElement.EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == LampId);
        Assert.Equal("Light", lamp.GetProperty("type").GetString());
        Assert.Equal("Zigbee", lamp.GetProperty("protocol").GetString());
    }

    [Fact]
    public async Task ConnectDevice_AsAdmin_ShouldListItWithRoomAndOnlineStatus()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid roomId = await this.CreateRoomAsync(admin, householdId, "Salon");

        HttpResponseMessage created = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices",
            admin,
            new { compatibleDeviceId = SensorId, name = "Capteur salon", roomId });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // A member sees it too (APP-03).
        string member = await this.RegisterAsync();
        await this.JoinHouseholdAsync(householdId, admin, member);

        HttpResponseMessage list = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/devices",
            member);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        using JsonDocument doc = await ReadJsonAsync(list);
        JsonElement device = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal("Capteur salon", device.GetProperty("name").GetString());
        Assert.Equal("Salon", device.GetProperty("roomName").GetString());
        Assert.Equal("Sensor", device.GetProperty("model").GetProperty("type").GetString());
        Assert.Equal("Online", device.GetProperty("status").GetString());
        Assert.Contains(
            device.GetProperty("readings").EnumerateArray(),
            reading => reading.GetProperty("key").GetString() == "temperature");

        // PIE-02: the room now counts one device.
        HttpResponseMessage rooms = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/rooms",
            member);
        using JsonDocument roomsDoc = await ReadJsonAsync(rooms);
        Assert.Equal(1, roomsDoc.RootElement[0].GetProperty("deviceCount").GetInt32());
    }

    [Fact]
    public async Task DeviceRoutes_AsMember_ShouldReturn403()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid deviceId = await this.ConnectLampAsync(admin, householdId, "Lampe");
        string member = await this.RegisterAsync();
        await this.JoinHouseholdAsync(householdId, admin, member);

        HttpResponseMessage connect = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices",
            member,
            new { compatibleDeviceId = LampId, name = "Autre lampe" });
        HttpResponseMessage update = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}/devices/{deviceId}",
            member,
            new { name = "Renommée" });
        HttpResponseMessage delete = await this.SendAsync(
            HttpMethod.Delete,
            $"/api/households/{householdId}/devices/{deviceId}",
            member);

        Assert.Equal(HttpStatusCode.Forbidden, connect.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task ListDevices_AsNonMember_ShouldReturn404()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        string outsider = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/devices",
            outsider);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ConnectDevice_WithDuplicateName_ShouldReturn409()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        await this.ConnectLampAsync(admin, householdId, "Lampe");

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices",
            admin,
            new { compatibleDeviceId = LampId, name = "LAMPE" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UpdateThenDeleteDevice_AsAdmin_ShouldApply()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid deviceId = await this.ConnectLampAsync(admin, householdId, "Lampe");

        HttpResponseMessage update = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}/devices/{deviceId}",
            admin,
            new { name = "Lampe bureau", description = "Sur le bureau" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        using (JsonDocument doc = await ReadJsonAsync(update))
        {
            Assert.Equal("Lampe bureau", doc.RootElement.GetProperty("name").GetString());
            Assert.Equal("Sur le bureau", doc.RootElement.GetProperty("description").GetString());
        }

        HttpResponseMessage delete = await this.SendAsync(
            HttpMethod.Delete,
            $"/api/households/{householdId}/devices/{deviceId}",
            admin);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        HttpResponseMessage list = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/devices",
            admin);
        using JsonDocument listDoc = await ReadJsonAsync(list);
        Assert.Equal(0, listDoc.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task DeleteRoom_ShouldKeepDeviceWithoutRoom()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid roomId = await this.CreateRoomAsync(admin, householdId, "Cuisine");
        await this.ConnectLampAsync(admin, householdId, "Lampe", roomId);

        HttpResponseMessage deleteRoom = await this.SendAsync(
            HttpMethod.Delete,
            $"/api/households/{householdId}/rooms/{roomId}",
            admin);
        Assert.Equal(HttpStatusCode.NoContent, deleteRoom.StatusCode);

        HttpResponseMessage list = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/devices",
            admin);
        using JsonDocument doc = await ReadJsonAsync(list);
        JsonElement device = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal(JsonValueKind.Null, device.GetProperty("roomId").ValueKind);
    }

    [Fact]
    public async Task RoomDevices_MoveBetweenRoomsThenRemove_ShouldFollowTheDevice()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid salon = await this.CreateRoomAsync(admin, householdId, "Salon");
        Guid cuisine = await this.CreateRoomAsync(admin, householdId, "Cuisine");
        Guid deviceId = await this.ConnectLampAsync(admin, householdId, "Lampe", salon);

        // PIE-04: the room lists its device with its state.
        using (JsonDocument salonDevices = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/households/{householdId}/rooms/{salon}/devices", admin)))
        {
            JsonElement device = Assert.Single(salonDevices.RootElement.EnumerateArray());
            Assert.Equal("Online", device.GetProperty("status").GetString());
            Assert.NotEqual(0, device.GetProperty("readings").GetArrayLength());
        }

        // PIE-06: move it to the kitchen (same id, one room at a time).
        HttpResponseMessage move = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}/devices/{deviceId}/room",
            admin,
            new { roomId = cuisine });
        Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        using (JsonDocument moved = await ReadJsonAsync(move))
        {
            Assert.Equal(deviceId, moved.RootElement.GetProperty("id").GetGuid());
            Assert.Equal("Cuisine", moved.RootElement.GetProperty("roomName").GetString());
        }

        Assert.Equal(0, await this.CountRoomDevicesAsync(admin, householdId, salon));
        Assert.Equal(1, await this.CountRoomDevicesAsync(admin, householdId, cuisine));

        // PIE-06: take it out of any room; it stays in the household.
        HttpResponseMessage remove = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}/devices/{deviceId}/room",
            admin,
            new { roomId = (Guid?)null });
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        Assert.Equal(0, await this.CountRoomDevicesAsync(admin, householdId, cuisine));

        using JsonDocument all = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/households/{householdId}/devices", admin));
        Assert.Equal(1, all.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task MoveDevice_AsMember_ShouldReturn403()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid salon = await this.CreateRoomAsync(admin, householdId, "Salon");
        Guid deviceId = await this.ConnectLampAsync(admin, householdId, "Lampe");
        string member = await this.RegisterAsync();
        await this.JoinHouseholdAsync(householdId, admin, member);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}/devices/{deviceId}/room",
            member,
            new { roomId = salon });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task MoveDevice_FromAnotherHousehold_ShouldReturn404()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid salon = await this.CreateRoomAsync(admin, householdId, "Salon");
        Guid otherHousehold = await this.CreateHouseholdAsync(admin);
        Guid foreignDevice = await this.ConnectLampAsync(admin, otherHousehold, "Lampe");

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}/devices/{foreignDevice}/room",
            admin,
            new { roomId = salon });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RoomDevices_WithUnknownRoom_ShouldReturn404()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/rooms/{Guid.NewGuid()}/devices",
            admin);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Commands_AsMember_ShouldChangeStateAndShowIt()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid deviceId = await this.ConnectLampAsync(admin, householdId, "Lampe");
        string member = await this.RegisterAsync();
        await this.JoinHouseholdAsync(householdId, admin, member);
        string commands = $"/api/households/{householdId}/devices/{deviceId}/commands";

        // CTL-01: turn off.
        HttpResponseMessage off = await this.SendAsync(HttpMethod.Post, commands, member, new { power = false });
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.Equal("off", await this.ReadingAsync(off, "power"));

        // CTL-04: the device page shows the real state.
        HttpResponseMessage current = await this.SendAsync(
            HttpMethod.Get, $"/api/households/{householdId}/devices/{deviceId}", member);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal("off", await this.ReadingAsync(current, "power"));

        // CTL-02: brightness.
        HttpResponseMessage dim = await this.SendAsync(HttpMethod.Post, commands, member, new { brightness = 25 });
        Assert.Equal("25", await this.ReadingAsync(dim, "brightness"));
    }

    [Theory]
    [InlineData(101, null)]
    [InlineData(-1, null)]
    [InlineData(null, "rouge")]
    public async Task Commands_WithOutOfRangeValue_ShouldReturn400(int? brightness, string? color)
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid deviceId = await this.ConnectLampAsync(admin, householdId, "Lampe");

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices/{deviceId}/commands",
            admin,
            new { brightness, color });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Commands_ShutterPosition_ShouldApplyAndRejectBrightness()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        HttpResponseMessage created = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices",
            admin,
            new { compatibleDeviceId = ShutterId, name = "Volet" });
        Guid deviceId;
        using (JsonDocument doc = await ReadJsonAsync(created))
        {
            deviceId = doc.RootElement.GetProperty("id").GetGuid();
        }
        string commands = $"/api/households/{householdId}/devices/{deviceId}/commands";

        // CTL-03: 0 = closed, 100 = open.
        HttpResponseMessage closed = await this.SendAsync(HttpMethod.Post, commands, admin, new { position = 0 });
        Assert.Equal("0", await this.ReadingAsync(closed, "position"));

        HttpResponseMessage wrong = await this.SendAsync(HttpMethod.Post, commands, admin, new { brightness = 50 });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
    }

    [Fact]
    public async Task Commands_AsStranger_ShouldReturn403()
    {
        string admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin);
        Guid deviceId = await this.ConnectLampAsync(admin, householdId, "Lampe");
        string stranger = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices/{deviceId}/commands",
            stranger,
            new { power = true });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    //
    //  Helpers
    //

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

    private async Task<int> CountRoomDevicesAsync(string token, Guid householdId, Guid roomId)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Get, $"/api/households/{householdId}/rooms/{roomId}/devices", token);
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetArrayLength();
    }

    private async Task<string?> ReadingAsync(HttpResponseMessage response, string key)
    {
        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("readings").EnumerateArray()
            .Where(reading => reading.GetProperty("key").GetString() == key)
            .Select(reading => reading.GetProperty("value").GetString())
            .FirstOrDefault();
    }

    private async Task<string> RegisterAsync()
    {
        HttpResponseMessage response = await this.client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                username = $"user{Guid.NewGuid():N}"[..20],
                email = $"device-{Guid.NewGuid():N}@example.com",
                password = "Password1!"
            });
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("access_token").GetString()!;
    }

    private async Task<Guid> CreateHouseholdAsync(string token)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, "/api/households", token, new { name = "Maison" });
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreateRoomAsync(string token, Guid householdId, string name)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{householdId}/rooms", token, new { name });
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> ConnectLampAsync(
        string token,
        Guid householdId,
        string name,
        Guid? roomId = null)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/devices",
            token,
            new { compatibleDeviceId = LampId, name, roomId });
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task JoinHouseholdAsync(Guid householdId, string adminToken, string memberToken)
    {
        HttpResponseMessage codeResponse = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{householdId}/invitation-code", adminToken);
        codeResponse.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(codeResponse);
        string code = doc.RootElement.GetProperty("invitationCode").GetString()!;

        HttpResponseMessage join = await this.SendAsync(
            HttpMethod.Post,
            "/api/households/memberships",
            memberToken,
            new { invitationCode = code });
        join.EnsureSuccessStatusCode();
    }
}
