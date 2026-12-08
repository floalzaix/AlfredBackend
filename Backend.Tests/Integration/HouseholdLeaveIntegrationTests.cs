/**
 * Exercises FOY-05 through authentication, HTTP routes and real relational persistence.
 * Memberships are seeded because invitation and role-management flows are separate stories.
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
public class HouseholdLeaveIntegrationTests(AlfredWebApplicationFactory factory)
{
    //
    //  Methods
    //

    [Theory]
    [InlineData(HouseholdRole.Member)]
    [InlineData(HouseholdRole.Admin)]
    public async Task Leave_WithAnotherAdmin_ShouldRemoveOnlyCallerAndRevokeHouseholdAccess(HouseholdRole role)
    {
        using var caller = await RegisterAsync();
        using var admin = await RegisterAsync();
        var householdId = await CreateHouseholdAsync(admin);
        var userId = await GetUserIdAsync(caller);
        await AddMemberAsync(householdId, userId, role);

        var response = await caller.DeleteAsync($"/api/households/{householdId}/members/me");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var households = await caller.GetFromJsonAsync<JsonElement[]>("/api/households");
        Assert.DoesNotContain(households!, item => item.GetProperty("id").GetGuid() == householdId);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.HouseholdMembers.AnyAsync(m => m.HouseholdId == householdId && m.UserId == userId));
        Assert.True(await db.Households.AnyAsync(h => h.Id == householdId));
        Assert.Single(await db.HouseholdMembers.Where(m => m.HouseholdId == householdId).ToListAsync());

        // Departed administrators cannot manage the household with their still-valid token.
        var update = await caller.PutAsJsonAsync($"/api/households/{householdId}", new { name = "Unauthorized change" });
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        var delete = await caller.DeleteAsync($"/api/households/{householdId}");
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        var members = await caller.GetAsync($"/api/households/{householdId}/members");
        Assert.Equal(HttpStatusCode.NotFound, members.StatusCode);
        var repeatedLeave = await caller.DeleteAsync($"/api/households/{householdId}/members/me");
        Assert.Equal(HttpStatusCode.NotFound, repeatedLeave.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Leave_AsLastAdmin_ShouldReturnConflictAndKeepMembership(bool hasMember)
    {
        using var admin = await RegisterAsync();
        var householdId = await CreateHouseholdAsync(admin);
        if (hasMember)
        {
            using var member = await RegisterAsync();
            await AddMemberAsync(householdId, await GetUserIdAsync(member), HouseholdRole.Member);
        }

        var response = await admin.DeleteAsync($"/api/households/{householdId}/members/me");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            "Vous êtes le dernier administrateur de ce foyer. Promouvez un autre membre ou supprimez le foyer avant de le quitter.",
            problem.GetProperty("detail").GetString());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(hasMember ? 2 : 1, await db.HouseholdMembers.CountAsync(m => m.HouseholdId == householdId));
        Assert.True(await db.Households.AnyAsync(h => h.Id == householdId));
    }

    [Fact]
    public async Task Leave_AsOutsiderOrForUnknownHousehold_ShouldReturnNotFound()
    {
        using var owner = await RegisterAsync();
        using var outsider = await RegisterAsync();
        var householdId = await CreateHouseholdAsync(owner);

        foreach (var id in new[] { householdId, Guid.NewGuid() })
        {
            var response = await outsider.DeleteAsync($"/api/households/{id}/members/me");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Single(await db.HouseholdMembers.Where(m => m.HouseholdId == householdId).ToListAsync());
    }

    [Fact]
    public async Task Leave_WithoutToken_ShouldRequireAuthentication()
    {
        using var client = factory.CreateClient();
        var response = await client.DeleteAsync($"/api/households/{Guid.NewGuid()}/members/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<HttpClient> RegisterAsync()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "member",
            email = $"leave-{Guid.NewGuid():N}@example.com",
            password = "Password1!"
        });
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", token.GetProperty("access_token").GetString());
        return client;
    }

    private static async Task<Guid> GetUserIdAsync(HttpClient client)
    {
        var user = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        return user.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateHouseholdAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/households", new { name = "FOY-05 home" });
        response.EnsureSuccessStatusCode();
        var household = await response.Content.ReadFromJsonAsync<JsonElement>();
        return household.GetProperty("id").GetGuid();
    }

    private async Task AddMemberAsync(Guid householdId, Guid userId, HouseholdRole role)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.HouseholdMembers.Add(new HouseholdMember
        {
            HouseholdId = householdId,
            UserId = userId,
            Role = role,
            JoinedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }
}
