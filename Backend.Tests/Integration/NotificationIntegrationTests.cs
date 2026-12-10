/** HTTP isolation and audit provenance; persistence conflicts are exercised across fresh scopes. */
using Backend.DAL;
using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Backend.Tests.Integration;

[Collection("Integration")]
public class NotificationIntegrationTests(AlfredWebApplicationFactory factory)
{
    private readonly HttpClient client = factory.CreateClient();

    [Fact]
    public async Task Feeds_AreIsolated_AndAuditKeepsActorNameAfterRename()
    {
        var (token, userId) = await Register();
        var (otherToken, otherId) = await Register();
        var home = await Send(HttpMethod.Post, "/api/households", token, new { name = "Audit home" });
        home.EnsureSuccessStatusCode();
        var homeId = (await Json(home)).GetProperty("id").GetGuid();
        var path = $"/api/households/{homeId}";
        (await Send(HttpMethod.Post, path + "/rooms", token, new { name = "Salon" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, path + "/activity", otherToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, path + "/notifications", otherToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, path + "/notifications", null)).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.HouseholdMembers.Add(new HouseholdMember { HouseholdId = homeId, UserId = otherId, Role = HouseholdRole.Member });
            var user = await db.Users.SingleAsync(u => u.Id == userId);
            user.Username = "Renamed actor";
            db.Set<HouseholdNotification>().Add(new HouseholdNotification
            {
                Id = Guid.NewGuid(),
                HouseholdId = homeId,
                DeviceId = Guid.NewGuid(),
                Kind = "offline",
                Message = "Test alert",
                OccurredAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, path + "/activity", otherToken)).StatusCode);
        var alerts = await Json(await Send(HttpMethod.Get, path + "/notifications", otherToken));
        Assert.Single(alerts.EnumerateArray());
        var logs = await Json(await Send(HttpMethod.Get, path + "/activity", token));
        Assert.Contains(logs.EnumerateArray(), l => l.GetProperty("message").GetString()!.Contains("Salon") &&
            l.GetProperty("username").GetString() == "NOT tester");
        Assert.All(logs.EnumerateArray(), l => Assert.EndsWith("Z", l.GetProperty("occurredAt").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, path + "/activity?offset=-1", token)).StatusCode);
        Assert.Empty((await Json(await Send(HttpMethod.Get, path + "/activity?offset=50", token))).EnumerateArray());
    }

    [Fact]
    public async Task Episodes_PersistAcrossScopes_StaleWritersCannotDuplicateEvents()
    {
        var (token, _) = await Register();
        var homeId = (await Json(await Send(HttpMethod.Post, "/api/households", token, new { name = "Episode home" }))).GetProperty("id").GetGuid();
        var deviceId = Guid.NewGuid();
        using (var setup = factory.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Devices.Add(new Device
            {
                Id = deviceId,
                HouseholdId = homeId,
                Name = "Test device",
                CompatibleDeviceId = Guid.Parse("8f1f5c2e-0001-4a6b-9c1d-000000000001"),
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var revision = Guid.NewGuid();
        using (var first = factory.Services.CreateScope())
        {
            var repo = first.ServiceProvider.GetRequiredService<INotificationRepository>();
            Assert.True(await repo.SaveAsync(new NotificationState { DeviceId = deviceId, Revision = revision, Offline = true }, null,
                [Event()], default));
        }
        using (var duplicate = factory.Services.CreateScope())
        {
            var repo = duplicate.ServiceProvider.GetRequiredService<INotificationRepository>();
            Assert.False(await repo.SaveAsync(new NotificationState { DeviceId = deviceId, Revision = Guid.NewGuid(), Offline = true }, null,
                [Event()], default));
            Assert.True((await repo.GetStateAsync(deviceId, default))!.Offline);
            Assert.True(await repo.SaveAsync(new NotificationState { DeviceId = deviceId, Revision = Guid.NewGuid() }, revision, [], default));
        }
        using (var stale = factory.Services.CreateScope())
        {
            var repo = stale.ServiceProvider.GetRequiredService<INotificationRepository>();
            Assert.False(await repo.SaveAsync(new NotificationState { DeviceId = deviceId, Revision = Guid.NewGuid(), Offline = true }, revision,
                [Event()], default));
            Assert.Single(await repo.GetNotificationsAsync(homeId, 0, default));
        }
        HouseholdNotification Event() => new()
        {
            Id = Guid.NewGuid(),
            HouseholdId = homeId,
            DeviceId = deviceId,
            OccurredAt = DateTime.UtcNow,
            Kind = "offline",
            Message = "Offline"
        };
    }

    private async Task<(string Token, Guid Id)> Register()
    {
        var registered = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "NOT tester",
            email = $"not-{Guid.NewGuid():N}@example.com",
            password = "Password1!"
        });
        registered.EnsureSuccessStatusCode();
        var token = (await Json(registered)).GetProperty("access_token").GetString()!;
        return (token, (await Json(await Send(HttpMethod.Get, "/api/auth/me", token))).GetProperty("id").GetGuid());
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
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }
}
