using System.Net;
using System.Text;
using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Auth;
using FamilyTree.Domain;
using FamilyTree.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyTree.Infrastructure.Identity;

public sealed class AuthService(
    UserManager<AppUser> users,
    FamilyTreeDbContext db,
    TokenService tokens,
    IEmailSender email,
    IGoogleTokenValidator google,
    IOptions<JwtOptions> jwtOptions,
    IOptions<AppOptions> appOptions,
    TimeProvider time) : IAuthService
{
    private const string GoogleProvider = "Google";

    private static UnauthorizedException InvalidCredentials() =>
        new("الإيميل أو الباسورد غلط.", "InvalidCredentials");

    private static UnauthorizedException SessionExpired() =>
        new("انتهت الجلسة، سجّل دخول تاني.", "SessionExpired");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ---------- register & confirm ----------

    public async Task<MessageResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var displayName = NameNormalizer.Clean(request.DisplayName);
        if (displayName.Length == 0) throw new DomainException("اكتب اسمك.");
        if (displayName.Length > AppUser.DisplayNameMaxLength)
            throw new DomainException($"الاسم لازم يكون {AppUser.DisplayNameMaxLength} حرف أو أقل.");

        var emailAddress = (request.Email ?? string.Empty).Trim();
        var user = new AppUser { UserName = emailAddress, Email = emailAddress, DisplayName = displayName };
        EnsureSucceeded(await users.CreateAsync(user, request.Password ?? string.Empty));

        await SendConfirmationAsync(user, ct);
        return new MessageResponse("سجلنا حسابك. بعتنالك إيميل فيه لينك تأكيد، دوس عليه وبعدين سجّل دخول.");
    }

    public async Task<AuthSession> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(request.UserId.ToString())
                   ?? throw new DomainException("لينك التأكيد غير صالح أو انتهى. اطلب لينك جديد.");

        if (!user.EmailConfirmed)
            EnsureSucceeded(await users.ConfirmEmailAsync(user, DecodeToken(request.Token)));

        return await SignInAsync(user, ct);
    }

    public async Task<MessageResponse> ResendConfirmationAsync(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync((request.Email ?? string.Empty).Trim());
        if (user is { EmailConfirmed: false }) await SendConfirmationAsync(user, ct);

        // Same answer either way, so this endpoint can't be used to discover who has an account.
        return new MessageResponse("لو الإيميل ده متسجل ومش متأكد، هيوصلك لينك تأكيد جديد.");
    }

    // ---------- sign in ----------

    public async Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync((request.Email ?? string.Empty).Trim()) ?? throw InvalidCredentials();

        if (await users.IsLockedOutAsync(user))
            throw new UnauthorizedException("الحساب اتقفل 10 دقايق بسبب محاولات كتير غلط. جرّب بعد شوية.", "LockedOut");

        if (!await users.CheckPasswordAsync(user, request.Password ?? string.Empty))
        {
            await users.AccessFailedAsync(user);
            throw InvalidCredentials();
        }
        await users.ResetAccessFailedCountAsync(user);

        if (!user.EmailConfirmed)
            throw new ForbiddenException("لازم تأكد إيميلك الأول. دوس على اللينك اللي في الإيميل اللي بعتناهولك.", "EmailNotConfirmed");

        return await SignInAsync(user, ct);
    }

    public async Task<AuthSession> GoogleLoginAsync(GoogleLoginRequest request, CancellationToken ct)
    {
        if (!google.IsConfigured) throw new DomainException("الدخول بـ Google مش متاح حاليًا.");

        var identity = await google.ValidateAsync(request.IdToken, ct)
                       ?? throw new UnauthorizedException("مقدرناش نتأكد من حساب Google. جرّب تاني.", "InvalidGoogleToken");

        var user = await users.FindByLoginAsync(GoogleProvider, identity.Subject);
        if (user is null)
        {
            if (!identity.EmailVerified)
                throw new UnauthorizedException("إيميل حساب Google ده مش متأكد.", "InvalidGoogleToken");

            user = await users.FindByEmailAsync(identity.Email);
            if (user is null)
            {
                user = new AppUser
                {
                    UserName = identity.Email,
                    Email = identity.Email,
                    EmailConfirmed = true,
                    DisplayName = DisplayNameFrom(identity),
                };
                EnsureSucceeded(await users.CreateAsync(user));
            }
            else if (!user.EmailConfirmed)
            {
                // Google has verified this address, which is all email confirmation proves.
                user.EmailConfirmed = true;
                EnsureSucceeded(await users.UpdateAsync(user));
            }

            EnsureSucceeded(await users.AddLoginAsync(user, new UserLoginInfo(GoogleProvider, identity.Subject, GoogleProvider)));
        }

        return await SignInAsync(user, ct);
    }

    public async Task<AuthSession> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) throw SessionExpired();

        var hash = TokenService.Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct) ?? throw SessionExpired();

        if (stored.RevokedAt is not null)
        {
            // A rotated token came back: someone else may hold a copy. End every session of this user.
            await RevokeAllAsync(stored.UserId, ct);
            throw SessionExpired();
        }
        if (stored.ExpiresAt <= Now) throw SessionExpired();

        var user = await users.FindByIdAsync(stored.UserId.ToString()) ?? throw SessionExpired();
        stored.RevokedAt = Now;
        return await SignInAsync(user, ct);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) return;
        var hash = TokenService.Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is { RevokedAt: null })
        {
            stored.RevokedAt = Now;
            await db.SaveChangesAsync(ct);
        }
    }

    // ---------- password reset ----------

    public async Task<MessageResponse> ForgotPasswordAsync(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync((request.Email ?? string.Empty).Trim());
        if (user is not null)
        {
            var token = EncodeToken(await users.GeneratePasswordResetTokenAsync(user));
            var link = Link("auth/reset-password", ("email", user.Email!), ("token", token));
            await email.SendAsync(user.Email!, "تغيير الباسورد - شجرة العائلة",
                Template(user.DisplayName, "طلبت تغيير الباسورد. دوس على اللينك ده عشان تختار باسورد جديد:", link, "تغيير الباسورد"), ct);
        }
        return new MessageResponse("لو الإيميل ده متسجل عندنا، هيوصلك لينك تغيير الباسورد.");
    }

    public async Task<MessageResponse> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync((request.Email ?? string.Empty).Trim())
                   ?? throw new DomainException("اللينك غير صالح أو انتهى. اطلب لينك جديد.");

        EnsureSucceeded(await users.ResetPasswordAsync(user, DecodeToken(request.Token), request.NewPassword ?? string.Empty));

        // The reset link reached the inbox, so the address is proven too.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
        }
        await users.SetLockoutEndDateAsync(user, null);
        await RevokeAllAsync(user.Id, ct);

        return new MessageResponse("غيّرنا الباسورد. سجّل دخول بالباسورد الجديد.");
    }

    // ---------- queries ----------

    public async Task<UserDto> GetUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw SessionExpired();
        return ToDto(user);
    }

    public AuthProvidersDto GetProviders() => new(google.ClientId);

    // ---------- helpers ----------

    private async Task<AuthSession> SignInAsync(AppUser user, CancellationToken ct)
    {
        var (accessToken, accessExpires) = tokens.CreateAccessToken(user);

        var refreshToken = TokenService.NewRefreshToken();
        var refreshExpires = Now.AddDays(jwtOptions.Value.RefreshTokenDays);
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = TokenService.Hash(refreshToken),
            CreatedAt = Now,
            ExpiresAt = refreshExpires,
        });
        await db.SaveChangesAsync(ct);

        return new AuthSession(new AuthResponse(accessToken, accessExpires, ToDto(user)), refreshToken, refreshExpires);
    }

    private async Task RevokeAllAsync(Guid userId, CancellationToken ct)
    {
        var now = Now;
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var token in active) token.RevokedAt = now;
        await db.SaveChangesAsync(ct);
    }

    private async Task SendConfirmationAsync(AppUser user, CancellationToken ct)
    {
        var token = EncodeToken(await users.GenerateEmailConfirmationTokenAsync(user));
        var link = Link("auth/confirm-email", ("userId", user.Id.ToString()), ("token", token));
        await email.SendAsync(user.Email!, "تأكيد الإيميل - شجرة العائلة",
            Template(user.DisplayName, "أهلًا بيك في شجرة العائلة! دوس على اللينك ده عشان تأكد إيميلك:", link, "تأكيد الإيميل"), ct);
    }

    private string Link(string path, params (string Key, string Value)[] query)
    {
        var url = $"{appOptions.Value.FrontendUrl.TrimEnd('/')}/{path}";
        return QueryHelpers.AddQueryString(url, query.Select(q => KeyValuePair.Create(q.Key, (string?)q.Value)));
    }

    private static string Template(string name, string text, string link, string action) =>
        $"""
        <div dir="rtl" style="font-family:Tahoma,sans-serif">
          <p>أهلًا {WebUtility.HtmlEncode(name)}،</p>
          <p>{text}</p>
          <p><a href="{WebUtility.HtmlEncode(link)}">{action}</a></p>
          <p style="color:#888">لو مش إنت اللي طلبت ده، تجاهل الإيميل.</p>
        </div>
        """;

    private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string DecodeToken(string? token)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token ?? string.Empty));
        }
        catch (FormatException)
        {
            throw new DomainException("اللينك غير صالح أو انتهى. اطلب لينك جديد.");
        }
    }

    private static string DisplayNameFrom(GoogleIdentity identity)
    {
        var name = NameNormalizer.Clean(identity.Name);
        if (name.Length == 0) name = identity.Email.Split('@')[0];
        return name.Length > AppUser.DisplayNameMaxLength ? name[..AppUser.DisplayNameMaxLength] : name;
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new DomainException(string.Join(" ", result.Errors.Select(e => e.Description).Distinct()));
    }

    private static UserDto ToDto(AppUser user) => new(user.Id, user.Email ?? string.Empty, user.DisplayName);
}
