namespace FamilyTree.Application.Auth;

public record RegisterRequest(string Email, string Password, string DisplayName);

public record LoginRequest(string Email, string Password);

public record GoogleLoginRequest(string IdToken);

public record ConfirmEmailRequest(Guid UserId, string Token);

public record EmailRequest(string Email);

public record ResetPasswordRequest(string Email, string Token, string NewPassword);

public record UserDto(Guid Id, string Email, string DisplayName);

/// <summary>Returned to the client. The refresh token is not in the body; it travels in an httpOnly cookie.</summary>
public record AuthResponse(string AccessToken, DateTime AccessTokenExpiresAt, UserDto User);

/// <summary>What a successful sign-in produces inside the server.</summary>
public record AuthSession(AuthResponse Response, string RefreshToken, DateTime RefreshTokenExpiresAt);

public record MessageResponse(string Message);

public record AuthProvidersDto(string? GoogleClientId);

/// <summary>Payload of a Google ID token that was verified to be issued for our client.</summary>
public record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name);
