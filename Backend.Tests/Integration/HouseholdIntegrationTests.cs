/**
 * Integration tests for the Household HTTP routes.
 *
 * FOY-03: only a household admin can rename the household.
 * A plain member gets 403, a non-member gets 404.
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
public class HouseholdIntegrationTests
{
    //
    //  Properties
    //

    private readonly HttpClient client;

    //
    //  Constructor
    //

    public HouseholdIntegrationTests(AlfredWebApplicationFactory factory)
    {
        this.client = factory.CreateClient();
    }

    //
    //  Methods
    //

    [Fact]
    public async Task RenameHousehold_AsAdmin_ShouldReturn204AndSaveName()
    {
        string adminToken = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(adminToken);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}",
            adminToken,
            new { name = "  Maison de vacances  " }
        );

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        HttpResponseMessage list = await this.SendAsync(
            HttpMethod.Get,
            "/api/households",
            adminToken
        );
        using JsonDocument doc = JsonDocument.Parse(
            await list.Content.ReadAsStringAsync()
        );
        Assert.Equal(
            "Maison de vacances",
            doc.RootElement[0].GetProperty("name").GetString()
        );
    }

    [Fact]
    public async Task RenameHousehold_AsMember_ShouldReturn403()
    {
        string adminToken = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(adminToken);

        string memberToken = await this.RegisterAsync();
        await this.JoinHouseholdAsync(householdId, adminToken, memberToken);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}",
            memberToken,
            new { name = "Piratage" }
        );

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RenameHousehold_AsNonMember_ShouldReturn404()
    {
        string adminToken = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(adminToken);

        string outsiderToken = await this.RegisterAsync();

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}",
            outsiderToken,
            new { name = "Piratage" }
        );

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RenameHousehold_WithEmptyName_ShouldReturn400()
    {
        string adminToken = await this.RegisterAsync();
        Guid householdId = await this.CreateHouseholdAsync(adminToken);

        HttpResponseMessage response = await this.SendAsync(
            HttpMethod.Put,
            $"/api/households/{householdId}",
            adminToken,
            new { name = "" }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    //
    //  Helpers
    //

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string token,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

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
                email = $"household-{Guid.NewGuid():N}@example.com",
                password = "Password1!"
            }
        );

        response.EnsureSuccessStatusCode();

        using JsonDocument doc = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync()
        );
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

        using JsonDocument doc = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync()
        );
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    // Admin generates a code, then the member redeems it (MEM-02).
    private async Task JoinHouseholdAsync(
        Guid householdId,
        string adminToken,
        string memberToken)
    {
        HttpResponseMessage codeResponse = await this.SendAsync(
            HttpMethod.Post,
            $"/api/households/{householdId}/invitation-code",
            adminToken
        );
        codeResponse.EnsureSuccessStatusCode();

        using JsonDocument doc = JsonDocument.Parse(
            await codeResponse.Content.ReadAsStringAsync()
        );
        string code = doc.RootElement
            .GetProperty("invitationCode")
            .GetString()!;

        HttpResponseMessage joinResponse = await this.SendAsync(
            HttpMethod.Post,
            "/api/households/memberships",
            memberToken,
            new { invitationCode = code }
        );
        joinResponse.EnsureSuccessStatusCode();
    }
}
