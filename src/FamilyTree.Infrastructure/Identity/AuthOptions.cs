namespace FamilyTree.Infrastructure.Identity;

public class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "FamilyTree";
    public string Audience { get; set; } = "FamilyTree";
    /// <summary>HMAC signing key, at least 32 characters. Never commit a production key.</summary>
    public string Key { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
}

public class AppOptions
{
    public const string Section = "App";

    /// <summary>Base URL of the Angular app; used to build links in emails.</summary>
    public string FrontendUrl { get; set; } = "http://localhost:4300";
}

public class GoogleAuthOptions
{
    public const string Section = "Google";

    /// <summary>OAuth client id from Google Cloud Console. Empty = Google sign-in disabled.</summary>
    public string? ClientId { get; set; }
}
