using Microsoft.AspNetCore.Hosting;

using System.Net;
using System.Net.Http.Json;

namespace Backend.Tests.Integration;

[Collection("Integration")]
public class LoginRateLimitTests
{
    [Fact]
    public async Task UnknownAccounts_AreLimitedByConnectionAddress_NotForwardedHeader()
    {
        await using var factory = new LimitedFactory();
        await ((IAsyncLifetime)factory).InitializeAsync();
        using var client = factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            client.DefaultRequestHeaders.Remove("X-Forwarded-For");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", $"192.0.2.{i + 1}");
            var response = await client.PostAsJsonAsync("/api/auth/login", new { email = $"unknown{i}@example.com", password = "wrong" });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        var blocked = await client.PostAsJsonAsync("/api/auth/login", new { email = "another@example.com", password = "wrong" });
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        await ((IAsyncLifetime)factory).DisposeAsync();
    }

    private sealed class LimitedFactory : AlfredWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("AuthRateLimitConfig:PermitLimit", "3");
        }
    }
}
