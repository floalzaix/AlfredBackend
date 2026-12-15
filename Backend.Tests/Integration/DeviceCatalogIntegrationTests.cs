/**
 * SUP-01: the real HTTP pipeline enforces platform roles, validates input,
 * persists catalog changes and preserves already connected devices.
 */
namespace Backend.Tests.Integration;

using Backend.DAL;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

[Collection("Integration")]
public class DeviceCatalogIntegrationTests
{
    private const string Catalog = "/api/admin/device-catalog";
    private readonly AlfredWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public DeviceCatalogIntegrationTests(AlfredWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Superadmin_CanCreateEditDeactivate_WithoutLosingConnectedDevices()
    {
        string superadmin = await RegisterAsync("Admin");
        string admin = await RegisterAsync();
        var household = await SendAsync(HttpMethod.Post, "/api/households", admin, new { name = "Home" });
        Assert.Equal(HttpStatusCode.Created, household.StatusCode);
        Guid householdId = (await JsonAsync(household)).GetProperty("id").GetGuid();

        var created = await SendAsync(HttpMethod.Post, Catalog, superadmin, ValidEntry());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var entry = await JsonAsync(created);
        Guid id = entry.GetProperty("id").GetGuid();
        Assert.True(entry.GetProperty("isActive").GetBoolean());
        Assert.Equal("Light", entry.GetProperty("type").GetString());
        Assert.Equal("Zigbee", entry.GetProperty("protocol").GetString());
        Assert.Equal("Lamp", entry.GetProperty("name").GetString());
        Assert.Equal("Maker", entry.GetProperty("manufacturer").GetString());

        var connected = await SendAsync(HttpMethod.Post,
            $"/api/households/{householdId}/devices", admin,
            new { compatibleDeviceId = id, name = "Living room" });
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        Guid deviceId = (await JsonAsync(connected)).GetProperty("id").GetGuid();

        var edited = await SendAsync(HttpMethod.Put, $"{Catalog}/{id}", superadmin,
            ValidEntry("Renamed lamp"));
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Equal("Renamed lamp", (await JsonAsync(edited)).GetProperty("name").GetString());

        for (int attempt = 0; attempt < 2; attempt++)
        {
            var disabled = await SendAsync(HttpMethod.Patch, $"{Catalog}/{id}", superadmin,
                new { isActive = false });
            Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
            Assert.False((await JsonAsync(disabled)).GetProperty("isActive").GetBoolean());
        }

        // Metadata edits preserve disabled state.
        var editedInactive = await SendAsync(HttpMethod.Put, $"{Catalog}/{id}", superadmin,
            ValidEntry("Inactive lamp"));
        Assert.False((await JsonAsync(editedInactive)).GetProperty("isActive").GetBoolean());

        var active = await SendAsync(HttpMethod.Get, "/api/devices/catalog", admin);
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        Assert.DoesNotContain((await JsonAsync(active)).EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == id);
        var managed = await SendAsync(HttpMethod.Get, Catalog, superadmin);
        Assert.Equal(HttpStatusCode.OK, managed.StatusCode);
        Assert.Contains((await JsonAsync(managed)).EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == id && !item.GetProperty("isActive").GetBoolean());

        var refused = await SendAsync(HttpMethod.Post,
            $"/api/households/{householdId}/devices", admin,
            new { compatibleDeviceId = id, name = "New connection" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        var existing = await SendAsync(HttpMethod.Get, $"/api/households/{householdId}/devices", admin);
        Assert.Equal(HttpStatusCode.OK, existing.StatusCode);
        Assert.Contains((await JsonAsync(existing)).EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == deviceId
                && item.GetProperty("status").GetString() == "Online");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HouseholdAdmin_AndOrdinaryUser_CannotManageCatalog(bool createHousehold)
    {
        string token = await RegisterAsync();
        // A genuine household Admin has a global User role.
        if (createHousehold)
        {
            var created = await SendAsync(HttpMethod.Post, "/api/households", token, new { name = "Home" });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Put, HttpMethod.Patch })
        {
            string url = method == HttpMethod.Put || method == HttpMethod.Patch
                ? $"{Catalog}/{Guid.NewGuid()}" : Catalog;
            object? body = method == HttpMethod.Get ? null
                : method == HttpMethod.Patch ? new { isActive = false } : ValidEntry();
            var response = await SendAsync(method, url, token, body);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Anonymous_CannotManageCatalog()
    {
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Put, HttpMethod.Patch })
        {
            string url = method == HttpMethod.Put || method == HttpMethod.Patch
                ? $"{Catalog}/{Guid.NewGuid()}" : Catalog;
            object? body = method == HttpMethod.Get ? null
                : method == HttpMethod.Patch ? new { isActive = false } : ValidEntry();
            var response = await SendAsync(method, url, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task RevokedSuperadminToken_CannotManageCatalog()
    {
        string token = await RegisterAsync("Admin");
        var logout = await SendAsync(HttpMethod.Post, "/api/auth/logout", token);
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        var response = await SendAsync(HttpMethod.Post, Catalog, token, ValidEntry());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task InvalidInput_Returns400_AndMissingEntryReturns404()
    {
        string token = await RegisterAsync("Admin");
        object[] invalid =
        [
            new { name = "", manufacturer = "Maker", type = "Light", protocol = "Zigbee" },
            new { name = "   ", manufacturer = "Maker", type = "Light", protocol = "Zigbee" },
            new { name = "Lamp", manufacturer = "  ", type = "Light", protocol = "Zigbee" },
            new { name = new string('x', 101), manufacturer = "Maker", type = "Light", protocol = "Zigbee" },
            new { name = "Lamp", manufacturer = new string('x', 101), type = "Light", protocol = "Zigbee" },
            new { name = "Lamp", manufacturer = "Maker", type = "Unknown", protocol = "Zigbee" },
            new { name = "Lamp", manufacturer = "Maker", type = "Light", protocol = "Unknown" },
            new { name = "Lamp", manufacturer = "Maker", type = 999, protocol = 999 },
            new { name = "Lamp", manufacturer = "Maker" }
        ];
        foreach (object body in invalid)
        {
            Assert.Equal(HttpStatusCode.BadRequest,
                (await SendAsync(HttpMethod.Post, Catalog, token, body)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await SendAsync(HttpMethod.Put, $"{Catalog}/{Guid.NewGuid()}", token, body)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest,
            (await SendAsync(HttpMethod.Patch, $"{Catalog}/{Guid.NewGuid()}", token, new { })).StatusCode);
        var missingUpdate = await SendAsync(HttpMethod.Put, $"{Catalog}/{Guid.NewGuid()}", token, ValidEntry());
        Assert.Equal(HttpStatusCode.NotFound, missingUpdate.StatusCode);
        Assert.Equal("Appareil introuvable dans le catalogue.",
            (await JsonAsync(missingUpdate)).GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(HttpMethod.Patch, $"{Catalog}/{Guid.NewGuid()}", token,
                new { isActive = false })).StatusCode);
    }

    [Fact]
    public async Task MalformedJson_ReturnsSafe400ProblemDetails()
    {
        string token = await RegisterAsync("Admin");
        using var request = new HttpRequestMessage(HttpMethod.Post, Catalog);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent("{", System.Text.Encoding.UTF8, "application/json");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await JsonAsync(response);
        Assert.Equal("Requête invalide.", problem.GetProperty("title").GetString());
        Assert.Equal("Le contenu de la requête est invalide.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task CurrentProfile_ExposesGlobalRole_ForCatalogNavigation()
    {
        foreach (string role in new[] { "User", "Admin" })
        {
            string token = await RegisterAsync(role);
            var response = await SendAsync(HttpMethod.Get, "/api/auth/me", token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(role, (await JsonAsync(response)).GetProperty("role").GetString());
        }
    }

    private static object ValidEntry(string name = " Lamp ") =>
        new { name, manufacturer = " Maker ", type = "Light", protocol = "Zigbee" };

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await _client.SendAsync(request);
    }

    private async Task<string> RegisterAsync(string role = "User")
    {
        string email = $"catalog-{Guid.NewGuid():N}@example.com";
        var registered = await _client.PostAsJsonAsync("/api/auth/register",
            new { username = $"u{Guid.NewGuid():N}"[..20], email, password = "Password1!" });
        registered.EnsureSuccessStatusCode();
        if (role == "User")
            return (await JsonAsync(registered)).GetProperty("access_token").GetString()!;

        // Test-only provisioning. The public registration endpoint always creates User.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(u => u.Email == email);
        user.Role = role;
        await db.SaveChangesAsync();
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "Password1!" });
        login.EnsureSuccessStatusCode();
        return (await JsonAsync(login)).GetProperty("access_token").GetString()!;
    }
}
