using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using FamilyTree.Application.Auth;
using FamilyTree.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FamilyTree.Tests;

/// <summary>Hosts the real API in memory with SQLite, a captured mailbox and a fake Google validator.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public FakeEmailSender Emails { get; } = new();
    public FakeGoogleValidator Google { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", "test-signing-key-that-is-long-enough-0123456789");
        builder.UseSetting("RateLimiting:AuthPermitLimit", "10000");
        builder.ConfigureServices(services =>
        {
            _connection.Open();
            services.RemoveAll<DbContextOptions<FamilyTreeDbContext>>();
            services.AddDbContext<FamilyTreeDbContext>(o => o.UseSqlite(_connection));

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
            services.RemoveAll<IGoogleTokenValidator>();
            services.AddSingleton<IGoogleTokenValidator>(Google);
        });
    }

    /// <summary>A client with the database created. Cookies are handled by hand so tests can replay old ones.</summary>
    public HttpClient NewClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<FamilyTreeDbContext>().Database.EnsureCreated();
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

public sealed class FakeEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Body)> Sent { get; } = [];

    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct)
    {
        lock (Sent) Sent.Add((to, subject, htmlBody));
        return Task.CompletedTask;
    }

    /// <summary>Query string of the link in the last email sent to <paramref name="to"/>.</summary>
    public Dictionary<string, string> LastLinkQuery(string to)
    {
        var body = Sent.Last(e => e.To == to).Body;
        var href = System.Net.WebUtility.HtmlDecode(Regex.Match(body, "href=\"([^\"]+)\"").Groups[1].Value);
        return QueryHelpers.ParseQuery(new Uri(href).Query).ToDictionary(kv => kv.Key, kv => kv.Value.ToString());
    }
}

public sealed class FakeGoogleValidator : IGoogleTokenValidator
{
    /// <summary>ID token string → identity Google would return. Unknown tokens are invalid.</summary>
    public Dictionary<string, GoogleIdentity> Tokens { get; } = [];
    public string? ClientId { get; set; } = "test-client.apps.googleusercontent.com";
    public bool IsConfigured => ClientId is not null;

    public Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken ct) =>
        Task.FromResult(Tokens.GetValueOrDefault(idToken));
}

internal static class HttpTestExtensions
{
    public const string RefreshCookie = "ft_refresh";

    public static string? RefreshCookieValue(this HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Select(c => c.Split(';')[0])
                .Where(c => c.StartsWith(RefreshCookie + "="))
                .Select(c => c[(RefreshCookie.Length + 1)..])
                .LastOrDefault(v => v.Length > 0)
            : null;

    public static Task<HttpResponseMessage> PostWithCookieAsync(this HttpClient client, string url, string? refreshToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (refreshToken is not null) request.Headers.Add("Cookie", $"{RefreshCookie}={refreshToken}");
        return client.SendAsync(request);
    }

    public static async Task<(string? Detail, string? Code)> ProblemAsync(this HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        return (root.TryGetProperty("detail", out var d) ? d.GetString() : null,
                root.TryGetProperty("code", out var c) ? c.GetString() : null);
    }

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>())!;
}
