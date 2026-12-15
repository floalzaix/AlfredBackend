/**
 * Integration tests for the profile routes under /auth/me.
 *
 * AUTH-05: change the username (unique, 409 otherwise).
 * AUTH-06: change the password (current one required).
 * AUTH-07: delete the account (blocked for the last admin).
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
public class AccountIntegrationTests
{
    //
    //  Properties
    //

    private const string Password = "Password1!";

    private readonly HttpClient client;

    //
    //  Constructor
    //

    public AccountIntegrationTests(AlfredWebApplicationFactory factory)
    {
        this.client = factory.CreateClient();
    }

    //
    //  Methods — AUTH-05
    //

    [Fact]
    public async Task UpdateUsername_ShouldReturnProfileAndShowInMembers()
    {
        Account account = await this.RegisterAsync();
        string newName = UniqueName();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Patch,
            "/api/auth/me/username",
            account.Token,
            new { username = newName }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument profile = await ReadJsonAsync(response);
        Assert.Equal(newName, profile.RootElement.GetProperty("username").GetString());

        // The members list reads the username from Users.
        Guid householdId = await this.CreateHouseholdAsync(account.Token);
        HttpResponseMessage members = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/members",
            account.Token
        );
        using JsonDocument list = await ReadJsonAsync(members);
        Assert.Equal(newName, list.RootElement[0].GetProperty("username").GetString());
    }

    [Fact]
    public async Task UpdateUsername_WhenTakenWithOtherCase_ShouldReturn409()
    {
        Account first = await this.RegisterAsync();
        Account second = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Patch,
            "/api/auth/me/username",
            second.Token,
            new { username = first.Username.ToUpperInvariant() }
        );

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    //
    //  Methods — AUTH-06
    //

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_ShouldReturn403()
    {
        Account account = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            "/api/auth/me/password",
            account.Token,
            new { currentPassword = "Wrong123!", newPassword = "NewPassword1!" }
        );

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_ShouldAllowNewLoginAndRevokeOtherSessions()
    {
        Account account = await this.RegisterAsync();
        string otherSession = await this.LoginAsync(account.Email, Password);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            "/api/auth/me/password",
            account.Token,
            new { currentPassword = Password, newPassword = "NewPassword1!" }
        );

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // The session that made the change stays valid.
        HttpResponseMessage me = await this.SendAsync(HttpMethod.Get, "/api/auth/me", account.Token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        // The other session is revoked (403, see Logout test).
        HttpResponseMessage other = await this.SendAsync(HttpMethod.Get, "/api/auth/me", otherSession);
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);

        HttpResponseMessage oldLogin = await this.client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = account.Email, password = Password }
        );
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        await this.LoginAsync(account.Email, "NewPassword1!");
    }

    //
    //  Methods — AUTH-07
    //

    [Fact]
    public async Task DeleteAccount_WhenLastAdmin_ShouldReturn409()
    {
        Account account = await this.RegisterAsync();
        await this.CreateHouseholdAsync(account.Token);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Delete,
            "/api/auth/me",
            account.Token,
            new { password = Password }
        );

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_WithWrongPassword_ShouldReturn403()
    {
        Account account = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Delete,
            "/api/auth/me",
            account.Token,
            new { password = "Wrong123!" }
        );

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_ShouldRemoveUserAndMemberships()
    {
        Account admin = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(admin.Token);
        Account member = await this.RegisterAsync();
        await this.JoinHouseholdAsync(householdId, admin.Token, member.Token);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Delete,
            "/api/auth/me",
            member.Token,
            new { password = Password }
        );

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        HttpResponseMessage login = await this.client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = member.Email, password = Password }
        );
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        HttpResponseMessage members = await this.SendAsync(
            HttpMethod.Get,
            $"/api/households/{householdId}/members",
            admin.Token
        );
        using JsonDocument list = await ReadJsonAsync(members);
        Assert.Equal(1, list.RootElement.GetArrayLength());
    }

    //
    //  Helpers
    //

    private sealed record Account(string Username, string Email, string Token);

    private static string UniqueName() => $"user{Guid.NewGuid():N}"[..20];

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

    private async Task<Account> RegisterAsync()
    {
        string username = UniqueName();
        string email = $"account-{Guid.NewGuid():N}@example.com";

        HttpResponseMessage response = await this.client.PostAsJsonAsync(
            "/api/auth/register",
            new { username, email, password = Password }
        );
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return new Account(
            username,
            email,
            doc.RootElement.GetProperty("access_token").GetString()!
        );
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        HttpResponseMessage response = await this.client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password }
        );
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("access_token").GetString()!;
    }

    private async Task<Guid> CreateHouseholdAsync(string token)
    {
        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Post,
            "/api/households",
            token,
            new { name = "Maison" }
        );
        response.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(response);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task JoinHouseholdAsync(Guid householdId, string adminToken, string memberToken)
    {
        HttpResponseMessage codeResponse = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/invitation-code",
            adminToken
        );
        codeResponse.EnsureSuccessStatusCode();

        using JsonDocument doc = await ReadJsonAsync(codeResponse);
        string code = doc.RootElement.GetProperty("invitationCode").GetString()!;

        HttpResponseMessage join = await this.SendAsync(
            HttpMethod.Post,
            "/api/households/memberships",
            memberToken,
            new { invitationCode = code }
        );
        join.EnsureSuccessStatusCode();
    }
}
