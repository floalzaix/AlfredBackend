/** TEC-04/05: exercise real validation, lockout persistence and private export through HTTP. */
using Backend.DAL;
using Backend.Models;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Backend.Tests.Integration;

[Collection("Integration")]
public class TechnicalStoriesTests(AlfredWebApplicationFactory factory)
{
    private readonly HttpClient client = factory.CreateClient();

    [Fact]
    public async Task Login_FiveFailuresBlockCorrectPassword_ExpiresAndResets()
    {
        var (email, token, id) = await Register();
        for (var i = 0; i < 4; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await Login(email, "wrong")).StatusCode);
        var blocked = await Login(email, "wrong");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login(email, "Password1!")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == id);
            Assert.Equal(5, user.FailedLoginCount);
            user.LoginBlockedUntil = DateTime.UtcNow.AddSeconds(-1);
            user.LoginFailureWindowStartedAt = DateTime.UtcNow.AddMinutes(-16);
            await db.SaveChangesAsync();
        }
        // A new HTTP scope sees the persisted expiry; no actual sleep is needed.
        (await Login(email, "Password1!")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(email, "wrong")).StatusCode);
        using var verification = factory.Services.CreateScope();
        Assert.Equal(1, (await verification.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync(u => u.Id == id)).FailedLoginCount);
    }

    [Fact]
    public async Task Login_SuccessResetsEarlierFailures_AndOtherAccountsAreIndependent()
    {
        var (email, _, _) = await Register();
        for (var i = 0; i < 4; i++) await Login(email, "wrong");
        (await Login(email, "Password1!")).EnsureSuccessStatusCode();
        for (var i = 0; i < 4; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await Login(email, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login(email, "wrong")).StatusCode);
        var (other, _, _) = await Register();
        (await Login(other, "Password1!")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Export_OnlyCurrentProfileAndMemberships_NoSecrets_ValidDownload()
    {
        var (email, token, id) = await Register();
        var (_, otherToken, otherId) = await Register();
        var home = await Send(HttpMethod.Post, "/api/households", token, new { name = "Foyer été" });
        var homeId = (await Json(home)).GetProperty("id").GetGuid();
        (await Send(HttpMethod.Post, "/api/households", otherToken, new { name = "Other private home" })).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.HouseholdMembers.Add(new HouseholdMember { HouseholdId = homeId, UserId = otherId, Role = HouseholdRole.Member, JoinedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var export = await Send(HttpMethod.Get, "/api/auth/me/export?userId=" + otherId, token);
        export.EnsureSuccessStatusCode();
        Assert.Equal("application/json", export.Content.Headers.ContentType?.MediaType);
        Assert.Contains("attachment", export.Content.Headers.ContentDisposition!.ToString());
        Assert.True(export.Headers.CacheControl?.NoStore);
        var json = await Json(export);
        Assert.Equal(id, json.GetProperty("profile").GetProperty("id").GetGuid());
        Assert.Equal(email, json.GetProperty("profile").GetProperty("email").GetString());
        var household = Assert.Single(json.GetProperty("households").EnumerateArray());
        Assert.Equal("Foyer été", household.GetProperty("name").GetString());
        Assert.Equal("Admin", household.GetProperty("role").GetString());
        Assert.EndsWith("Z", household.GetProperty("joinedAt").GetString());
        foreach (var secret in new[] { "password", "token", "invitation", "Other private home", otherId.ToString() })
            Assert.DoesNotContain(secret, json.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/auth/me/export", null)).StatusCode);
        (await Send(HttpMethod.Post, "/api/auth/logout", token)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/api/auth/me/export", token)).StatusCode);
    }

    [Fact]
    public async Task Export_WithoutHouseholds_ReturnsEmptyArray()
    {
        var (_, token, _) = await Register();
        var result = await Json(await Send(HttpMethod.Get, "/api/auth/me/export", token));
        Assert.Empty(result.GetProperty("households").EnumerateArray());
    }

    [Fact]
    public async Task Validation_RejectsOversizedAndBlankInput_BeforeAuthentication()
    {
        foreach (var body in new[] {
            new { username = new string('a',65), email = "valid@example.com", password = "Password1!" },
            new { username = "   ", email = "valid@example.com", password = "Password1!" },
            new { username = "valid", email = new string('a',250) + "@example.com", password = "Password1!" },
            new { username = "valid", email = "valid@example.com", password = "Password1!" + new string('a',129) } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Login("valid@example.com", new string('a', 129))).StatusCode);
    }

    private Task<HttpResponseMessage> Login(string email, string password) => client.PostAsJsonAsync("/api/auth/login", new { email, password });
    private async Task<(string Email, string Token, Guid Id)> Register()
    {
        var email = $"tec-{Guid.NewGuid():N}@example.com";
        var registered = await client.PostAsJsonAsync("/api/auth/register", new { username = "TEC tester", email, password = "Password1!" });
        registered.EnsureSuccessStatusCode();
        var token = (await Json(registered)).GetProperty("access_token").GetString()!;
        var profile = await Json(await Send(HttpMethod.Get, "/api/auth/me", token));
        return (email, token, profile.GetProperty("id").GetGuid());
    }
    private async Task<HttpResponseMessage> Send(HttpMethod method, string path, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }
    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }
}
