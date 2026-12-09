/**
 * Integration tests for the platform administration (SUP-02 to SUP-04).
 *
 * The platform admin is provisioned in the test database, like the
 * SUP-01 tests (registration always creates "User" accounts).
 */

//
//  Imports
//

namespace Backend.Tests.Integration;

using Backend.DAL;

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
public class AdminIntegrationTests
{
    //
    //  Properties
    //

    // Seeded "Ampoule connectée blanche".
    private const string LampId = "8f1f5c2e-0001-4a6b-9c1d-000000000001";
    private const string Password = "Password1!";

    private readonly AlfredWebApplicationFactory factory;
    private readonly HttpClient client;

    //
    //  Constructor
    //

    public AdminIntegrationTests(AlfredWebApplicationFactory factory)
    {
        this.factory = factory;
        this.client = factory.CreateClient();
    }

    //
    //  Methods
    //

    [Fact]
    public async Task AdminRoutes_ForHouseholdAdminOrUser_ShouldReturn403()
    {
        Account owner = await this.RegisterAsync();
        await this.CreateHouseholdAsync(owner.Token, "Maison");

        foreach (string url in new[] { "/api/admin/households", "/api/admin/users", "/api/admin/logs" })
        {
            HttpResponseMessage response = await this.SendAsync(HttpMethod.Get, url, owner.Token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Maintenance_ShouldListHouseholdsAndDevicesReadOnly()
    {
        Account owner = await this.RegisterAsync();
        string name = $"Chalet {Guid.NewGuid():N}"[..20];
        Guid householdId = await this.CreateHouseholdAsync(owner.Token, name);
        Guid lamp = await this.ConnectLampAsync(owner.Token, householdId);
        Account admin = await this.RegisterAsync(platformAdmin: true);

        // SUP-02: list (search by name) and detail with live states.
        using (JsonDocument list = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/admin/households?search={Uri.EscapeDataString(name)}", admin.Token)))
        {
            JsonElement household = Assert.Single(list.RootElement.EnumerateArray());
            Assert.Equal(1, household.GetProperty("deviceCount").GetInt32());
            Assert.Equal(owner.Username, household.GetProperty("adminUsernames")[0].GetString());
        }

        using (JsonDocument detail = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/admin/households/{householdId}", admin.Token)))
        {
            Assert.Equal(1, detail.RootElement.GetProperty("onlineCount").GetInt32());
            Assert.Equal("Online", detail.RootElement.GetProperty("devices")[0].GetProperty("status").GetString());
            Assert.Equal("Admin", detail.RootElement.GetProperty("members")[0].GetProperty("role").GetString());
        }

        // No control from this role: not a member of the household.
        HttpResponseMessage command = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{householdId}/devices/{lamp}/commands", admin.Token, new { power = false });
        Assert.Equal(HttpStatusCode.Forbidden, command.StatusCode);
    }

    [Fact]
    public async Task SuspendedAccount_ShouldBeLoggedOutAndUnableToLogIn()
    {
        Account user = await this.RegisterAsync();
        Account admin = await this.RegisterAsync(platformAdmin: true);
        string status = $"/api/admin/users/{user.Id}/status";

        HttpResponseMessage suspended = await this.SendAsync(
            HttpMethod.Patch, status, admin.Token, new { isSuspended = true, reason = "Spam" });
        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
        using (JsonDocument doc = await ReadJsonAsync(suspended))
        {
            Assert.True(doc.RootElement.GetProperty("isSuspended").GetBoolean());
            Assert.Equal("Spam", doc.RootElement.GetProperty("suspensionReason").GetString());
        }

        // Current session revoked at once, new login refused.
        HttpResponseMessage me = await this.SendAsync(HttpMethod.Get, "/api/auth/me", user.Token);
        Assert.Equal(HttpStatusCode.Forbidden, me.StatusCode);
        HttpResponseMessage login = await this.client.PostAsJsonAsync(
            "/api/auth/login", new { email = user.Email, password = Password });
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);

        // Reactivated: can log in again.
        (await this.SendAsync(HttpMethod.Patch, status, admin.Token, new { isSuspended = false }))
            .EnsureSuccessStatusCode();
        HttpResponseMessage again = await this.client.PostAsJsonAsync(
            "/api/auth/login", new { email = user.Email, password = Password });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task Suspend_OwnAccount_ShouldReturn409()
    {
        Account admin = await this.RegisterAsync(platformAdmin: true);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Patch, $"/api/admin/users/{admin.Id}/status", admin.Token, new { isSuspended = true });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Logs_ShouldBeFilterableByTypeAndDate()
    {
        DateTime start = DateTime.UtcNow.AddSeconds(-1);
        Account user = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(user.Token, "Maison");
        await this.ConnectLampAsync(user.Token, householdId);
        await this.client.PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = "Wrong123!" });
        Account admin = await this.RegisterAsync(platformAdmin: true);
        string from = Uri.EscapeDataString(start.ToString("O"));

        // Security events of this test only.
        using (JsonDocument security = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/admin/logs?type=Security&from={from}&limit=500", admin.Token)))
        {
            JsonElement[] logs = security.RootElement.EnumerateArray().ToArray();
            Assert.All(logs, log => Assert.Equal("Security", log.GetProperty("type").GetString()));
            Assert.Contains(logs, log =>
                log.GetProperty("level").GetString() == "Warning"
                && log.GetProperty("message").GetString()!.Contains(user.Email));
        }

        using (JsonDocument device = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/admin/logs?type=Device&from={from}&limit=500", admin.Token)))
        {
            Assert.Contains(device.RootElement.EnumerateArray(), log =>
                log.GetProperty("householdId").GetGuid() == householdId);
        }

        // Future window: nothing.
        string future = Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("O"));
        using (JsonDocument empty = await ReadJsonAsync(await this.SendAsync(
            HttpMethod.Get, $"/api/admin/logs?from={future}", admin.Token)))
        {
            Assert.Equal(0, empty.RootElement.GetArrayLength());
        }
    }

    [Theory]
    [InlineData("?type=Unknown")]
    [InlineData("?level=Fatal")]
    [InlineData("?from=2026-12-08T10:00:00Z&to=2026-12-01T10:00:00Z")]
    public async Task Logs_WithInvalidFilter_ShouldReturn400(string query)
    {
        Account admin = await this.RegisterAsync(platformAdmin: true);

        HttpResponseMessage response = await this.SendAsync(HttpMethod.Get, $"/api/admin/logs{query}", admin.Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    //
    //  Helpers
    //

    private sealed record Account(Guid Id, string Username, string Email, string Token);

    private async Task<Account> RegisterAsync(bool platformAdmin = false)
    {
        string username = $"u{Guid.NewGuid():N}"[..20];
        string email = $"admin-{Guid.NewGuid():N}@example.com";
        (await this.client.PostAsJsonAsync("/api/auth/register", new { username, email, password = Password }))
            .EnsureSuccessStatusCode();

        Guid id;
        using (IServiceScope scope = this.factory.Services.CreateScope())
        {
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(item => item.Email == email);
            id = user.Id;
            if (platformAdmin)
            {
                // Test-only provisioning, as in DeviceCatalogIntegrationTests.
                user.Role = "Admin";
                await db.SaveChangesAsync();
            }
        }

        HttpResponseMessage login = await this.client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        using JsonDocument doc = await ReadJsonAsync(login);
        return new Account(id, username, email, doc.RootElement.GetProperty("access_token").GetString()!);
    }

    private async Task<Guid> CreateHouseholdAsync(string token, string name)
    {
        HttpResponseMessage response = await this.SendAsync(HttpMethod.Post, "/api/households", token, new { name });
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> ConnectLampAsync(string token, Guid householdId)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post, $"/api/households/{householdId}/devices", token,
            new { compatibleDeviceId = LampId, name = "Lampe" });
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
}
