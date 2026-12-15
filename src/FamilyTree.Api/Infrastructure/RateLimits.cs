using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace FamilyTree.Api.Infrastructure;

public static class RateLimits
{
    /// <summary>Guessing secret codes: a few tries per minute per IP.</summary>
    public const string SecretCode = "secret-code";

    /// <summary>Sending requests / suggestions (and the e-mails they trigger).</summary>
    public const string Requests = "requests";

    public static IServiceCollection AddAppRateLimits(this IServiceCollection services, IConfiguration config) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(SecretCode, http => PerIp(http, config.GetValue("RateLimiting:SecretCodePerMinute", 10)));
            options.AddPolicy(Requests, http => PerIp(http, config.GetValue("RateLimiting:RequestsPerMinute", 10)));
            options.OnRejected = async (ctx, ct) =>
            {
                ctx.HttpContext.Response.ContentType = "application/problem+json";
                await ctx.HttpContext.Response.WriteAsJsonAsync(new
                {
                    status = 429,
                    detail = "محاولات كتير ورا بعض. استنى دقيقة وجرّب تاني.",
                }, ct);
            };
        });

    private static RateLimitPartition<string> PerIp(HttpContext http, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
}
