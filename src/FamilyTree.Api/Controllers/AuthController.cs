using FamilyTree.Api.Infrastructure;
using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;

namespace FamilyTree.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting(AuthSetup.AuthRateLimitPolicy)]
public class AuthController(IAuthService auth) : ControllerBase
{
    /// <summary>httpOnly cookie holding the refresh token; only sent to /api/auth.</summary>
    public const string RefreshCookie = "ft_refresh";
    private const string CookiePath = "/api/auth";

    [HttpGet("providers")]
    public AuthProvidersDto Providers() => auth.GetProviders();

    [HttpPost("register")]
    public Task<MessageResponse> Register(RegisterRequest request, CancellationToken ct) => auth.RegisterAsync(request, ct);

    [HttpPost("confirm-email")]
    public async Task<AuthResponse> ConfirmEmail(ConfirmEmailRequest request, CancellationToken ct) =>
        Issue(await auth.ConfirmEmailAsync(request, ct));

    [HttpPost("resend-confirmation")]
    public Task<MessageResponse> ResendConfirmation(EmailRequest request, CancellationToken ct) =>
        auth.ResendConfirmationAsync(request, ct);

    [HttpPost("login")]
    public async Task<AuthResponse> Login(LoginRequest request, CancellationToken ct) =>
        Issue(await auth.LoginAsync(request, ct));

    [HttpPost("google")]
    public async Task<AuthResponse> Google(GoogleLoginRequest request, CancellationToken ct) =>
        Issue(await auth.GoogleLoginAsync(request, ct));

    [HttpPost("refresh")]
    public async Task<AuthResponse> Refresh(CancellationToken ct)
    {
        try
        {
            return Issue(await auth.RefreshAsync(Request.Cookies[RefreshCookie], ct));
        }
        catch (UnauthorizedException)
        {
            ClearCookie();
            throw;
        }
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await auth.LogoutAsync(Request.Cookies[RefreshCookie], ct);
        ClearCookie();
        return NoContent();
    }

    [HttpPost("forgot-password")]
    public Task<MessageResponse> ForgotPassword(EmailRequest request, CancellationToken ct) =>
        auth.ForgotPasswordAsync(request, ct);

    [HttpPost("reset-password")]
    public Task<MessageResponse> ResetPassword(ResetPasswordRequest request, CancellationToken ct) =>
        auth.ResetPasswordAsync(request, ct);

    [Authorize]
    [HttpGet("me")]
    public Task<UserDto> Me(CancellationToken ct) =>
        auth.GetUserAsync(Guid.Parse(User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value), ct);

    private AuthResponse Issue(AuthSession session)
    {
        Response.Cookies.Append(RefreshCookie, session.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = session.RefreshTokenExpiresAt,
        });
        return session.Response;
    }

    private void ClearCookie() => Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = CookiePath });
}
