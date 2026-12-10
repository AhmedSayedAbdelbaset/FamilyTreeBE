namespace FamilyTree.Application.Auth;

public interface IAuthService
{
    Task<MessageResponse> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<AuthSession> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken ct);
    Task<MessageResponse> ResendConfirmationAsync(EmailRequest request, CancellationToken ct);
    Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<AuthSession> GoogleLoginAsync(GoogleLoginRequest request, CancellationToken ct);
    Task<AuthSession> RefreshAsync(string? refreshToken, CancellationToken ct);
    Task LogoutAsync(string? refreshToken, CancellationToken ct);
    Task<MessageResponse> ForgotPasswordAsync(EmailRequest request, CancellationToken ct);
    Task<MessageResponse> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct);
    Task<UserDto> GetUserAsync(Guid userId, CancellationToken ct);
    AuthProvidersDto GetProviders();
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct);
}

public interface IGoogleTokenValidator
{
    /// <summary>Returns null when the token is invalid or not issued for our client.</summary>
    Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken ct);

    bool IsConfigured { get; }
    string? ClientId { get; }
}
