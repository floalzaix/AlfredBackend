using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

using System.Globalization;
using System.Threading.RateLimiting;

namespace Backend.API;

public static class AuthRateLimiting
{
    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<AuthRateLimitConfig>().BindConfiguration("AuthRateLimitConfig")
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddRateLimiter(options =>
        {
            options.AddPolicy("Authentication", context =>
            {
                var config = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitConfig>>().Value;
                // Never trust a client-supplied X-Forwarded-For header here.
                return RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = config.PermitLimit,
                        Window = TimeSpan.FromSeconds(config.WindowSeconds),
                        QueueLimit = 0
                    });
            });
            options.OnRejected = async (context, cancellationToken) =>
            {
                var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry)
                    ? Math.Max(1, (int)Math.Ceiling(retry.TotalSeconds)) : 60;
                context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                await Results.Problem(statusCode: 429, title: "Trop de tentatives",
                    detail: "Veuillez patienter avant de réessayer de vous connecter.").ExecuteAsync(context.HttpContext);
            };
        });
        return services;
    }
}
