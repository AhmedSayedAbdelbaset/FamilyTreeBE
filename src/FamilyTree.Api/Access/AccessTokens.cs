using System.Text.Json;
using FamilyTree.Application.Access;
using Microsoft.AspNetCore.DataProtection;

namespace FamilyTree.Api.Access;

/// <summary>Signs and reads the access token a browser gets after entering a code or its name.</summary>
public sealed class AccessTokens(IDataProtectionProvider provider)
{
    public const string HeaderName = "X-Family-Access";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private readonly ITimeLimitedDataProtector _protector =
        provider.CreateProtector("FamilyTree.Access.v1").ToTimeLimitedDataProtector();

    public string Create(AccessGrant grant) => _protector.Protect(JsonSerializer.Serialize(grant), Lifetime);

    public AccessGrant? Read(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try
        {
            return JsonSerializer.Deserialize<AccessGrant>(_protector.Unprotect(token));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException)
        {
            return null; // expired, tampered with, or signed with an old key: treat as a visitor
        }
    }
}

/// <summary>The grant carried by the current HTTP request's header.</summary>
public sealed class HttpCurrentAccess(IHttpContextAccessor http, AccessTokens tokens) : ICurrentAccess
{
    private AccessGrant? _grant;
    private bool _read;

    public AccessGrant? Grant
    {
        get
        {
            if (_read) return _grant;
            _read = true;
            _grant = tokens.Read(http.HttpContext?.Request.Headers[AccessTokens.HeaderName]);
            return _grant;
        }
    }
}

/// <summary>What the browser keeps: the token plus what it allows, for the page header and buttons.</summary>
public record AccessResponse(string Token, Guid FamilyId, AccessRole Role, string Name, Guid? PersonId)
{
    public static AccessResponse From(AccessGrant grant, AccessTokens tokens) =>
        new(tokens.Create(grant), grant.FamilyId, grant.Role, grant.Name, grant.PersonId);
}
