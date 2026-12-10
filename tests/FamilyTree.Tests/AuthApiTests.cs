using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FamilyTree.Application.Auth;

namespace FamilyTree.Tests;

public class AuthApiTests : IDisposable
{
    private const string Email = "ahmed@example.com";
    private const string Password = "secret123";

    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public AuthApiTests() => _client = _factory.NewClient();

    public void Dispose() => _factory.Dispose();

    private Task<HttpResponseMessage> Register(string email = Email, string password = Password) =>
        _client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password, "أحمد سيد"));

    private Task<HttpResponseMessage> Login(string email = Email, string password = Password) =>
        _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));

    private async Task<HttpResponseMessage> RegisterAndConfirm()
    {
        (await Register()).EnsureSuccessStatusCode();
        var q = _factory.Emails.LastLinkQuery(Email);
        var confirm = await _client.PostAsJsonAsync("/api/auth/confirm-email",
            new ConfirmEmailRequest(Guid.Parse(q["userId"]), q["token"]));
        confirm.EnsureSuccessStatusCode();
        return confirm;
    }

    private async Task<HttpResponseMessage> Me(string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task Register_confirm_then_login_gives_a_working_access_token_and_refresh_cookie()
    {
        await RegisterAndConfirm();

        var login = await Login();
        login.EnsureSuccessStatusCode();
        var auth = await login.ReadAsync<AuthResponse>();
        var me = await Me(auth.AccessToken);

        Assert.Equal("أحمد سيد", auth.User.DisplayName);
        Assert.NotNull(login.RefreshCookieValue());
        Assert.Contains("httponly", login.Headers.GetValues("Set-Cookie").First(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(Email, (await me.ReadAsync<UserDto>()).Email);
    }

    [Fact]
    public async Task Confirm_link_points_to_the_frontend_on_port_4300()
    {
        await Register();

        var body = _factory.Emails.Sent.Single().Body;

        Assert.Contains("http://localhost:4300/auth/confirm-email?", body);
    }

    [Fact]
    public async Task Login_before_confirming_email_is_forbidden_with_a_code()
    {
        await Register();

        var login = await Login();
        var (detail, code) = await login.ProblemAsync();

        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal("EmailNotConfirmed", code);
        Assert.Contains("تأكد إيميلك", detail);
    }

    [Fact]
    public async Task Wrong_password_is_rejected_and_five_failures_lock_the_account()
    {
        await RegisterAndConfirm();

        var first = await Login(password: "wrong-pass1");
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal("InvalidCredentials", (await first.ProblemAsync()).Code);

        for (var i = 0; i < 4; i++) await Login(password: "wrong-pass1");
        var locked = await Login();

        Assert.Equal("LockedOut", (await locked.ProblemAsync()).Code);
    }

    [Fact]
    public async Task Unknown_email_gets_the_same_answer_as_a_wrong_password()
    {
        var login = await Login(email: "nobody@example.com");

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Equal("InvalidCredentials", (await login.ProblemAsync()).Code);
    }

    [Fact]
    public async Task Duplicate_email_and_weak_password_return_arabic_messages()
    {
        await Register();

        var duplicate = await Register();
        var weak = await Register(email: "other@example.com", password: "short");

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal("الإيميل ده متسجل بالفعل. جرّب تسجّل دخول.", (await duplicate.ProblemAsync()).Detail);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Contains("8 حروف", (await weak.ProblemAsync()).Detail);
        Assert.Contains("رقم", (await weak.ProblemAsync()).Detail);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_reusing_an_old_one_ends_all_sessions()
    {
        var confirm = await RegisterAndConfirm();
        var first = confirm.RefreshCookieValue()!;

        var refreshed = await _client.PostWithCookieAsync("/api/auth/refresh", first);
        refreshed.EnsureSuccessStatusCode();
        var second = refreshed.RefreshCookieValue()!;
        Assert.NotEqual(first, second);

        var replay = await _client.PostWithCookieAsync("/api/auth/refresh", first);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("SessionExpired", (await replay.ProblemAsync()).Code);

        // The legitimate holder of the newer token is signed out too.
        var afterTheft = await _client.PostWithCookieAsync("/api/auth/refresh", second);
        Assert.Equal(HttpStatusCode.Unauthorized, afterTheft.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var token = (await RegisterAndConfirm()).RefreshCookieValue()!;

        var logout = await _client.PostWithCookieAsync("/api/auth/logout", token);
        var refresh = await _client.PostWithCookieAsync("/api/auth/refresh", token);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Forgot_and_reset_password_changes_it_and_signs_out_other_sessions()
    {
        var oldSession = (await RegisterAndConfirm()).RefreshCookieValue()!;

        (await _client.PostAsJsonAsync("/api/auth/forgot-password", new EmailRequest(Email))).EnsureSuccessStatusCode();
        var q = _factory.Emails.LastLinkQuery(Email);
        var reset = await _client.PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(q["email"], q["token"], "newpass456"));

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(password: "newpass456")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostWithCookieAsync("/api/auth/refresh", oldSession)).StatusCode);
    }

    [Fact]
    public async Task Forgot_password_for_unknown_email_answers_the_same_and_sends_nothing()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/forgot-password", new EmailRequest("nobody@example.com"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(_factory.Emails.Sent);
    }

    [Fact]
    public async Task Reset_with_a_bad_token_is_rejected()
    {
        await RegisterAndConfirm();

        var reset = await _client.PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(Email, "bm90LWEtdG9rZW4", "newpass456"));

        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
    }

    [Fact]
    public async Task Google_sign_in_creates_a_confirmed_user_once_and_reuses_it()
    {
        _factory.Google.Tokens["good"] = new GoogleIdentity("google-sub-1", "g@example.com", true, "محمد كامل");

        var first = await _client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("good"));
        var second = await _client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("good"));

        first.EnsureSuccessStatusCode();
        var a = await first.ReadAsync<AuthResponse>();
        var b = await second.ReadAsync<AuthResponse>();
        Assert.Equal(a.User.Id, b.User.Id);
        Assert.Equal("محمد كامل", a.User.DisplayName);
        Assert.NotNull(first.RefreshCookieValue());
    }

    [Fact]
    public async Task Google_sign_in_links_to_an_existing_unconfirmed_account_with_the_same_email()
    {
        (await Register()).EnsureSuccessStatusCode();
        _factory.Google.Tokens["good"] = new GoogleIdentity("google-sub-2", Email, true, "Ahmed");

        var google = await _client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("good"));

        google.EnsureSuccessStatusCode();
        Assert.Equal("أحمد سيد", (await google.ReadAsync<AuthResponse>()).User.DisplayName);
        // Google proved the address, so the password login now works without the email link.
        Assert.Equal(HttpStatusCode.OK, (await Login()).StatusCode);
    }

    [Fact]
    public async Task Google_rejects_invalid_tokens_and_reports_when_not_configured()
    {
        var invalid = await _client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("forged"));
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Equal("InvalidGoogleToken", (await invalid.ProblemAsync()).Code);

        _factory.Google.ClientId = null;
        var disabled = await _client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("anything"));
        var providers = await _client.GetFromJsonAsync<AuthProvidersDto>("/api/auth/providers");

        Assert.Equal(HttpStatusCode.BadRequest, disabled.StatusCode);
        Assert.Null(providers!.GoogleClientId);
    }

    [Fact]
    public async Task Me_requires_a_valid_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Me("not-a-jwt")).StatusCode);
    }

    [Fact]
    public async Task Phase_one_endpoints_still_work_without_signing_in()
    {
        var families = await _client.GetAsync("/api/families");

        Assert.Equal(HttpStatusCode.OK, families.StatusCode);
    }
}
