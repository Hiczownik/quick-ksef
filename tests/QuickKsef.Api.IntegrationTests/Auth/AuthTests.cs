using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace QuickKsef.Api.IntegrationTests.Auth;

[Collection(ApiTestGroup.Name)]
public class AuthTests(QuickKsefApiFactory factory)
{
    private const string Password = "Correct-horse-1";
    private readonly HttpClient _client = factory.CreateApiClient();

    [Fact]
    public async Task Register_returns_201_with_the_new_user()
    {
        var email = NewEmail();

        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserDto>();
        Assert.Equal(email, user!.Email);
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [Fact]
    public async Task Register_with_taken_email_returns_409()
    {
        var email = await RegisterAsync();

        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Auth.EmailTaken", await ReadProblemCodeAsync(response));
    }

    [Fact]
    public async Task Register_with_weak_password_returns_400_with_password_errors()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email = NewEmail(), password = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        Assert.True(problem!.Errors.ContainsKey("password"));
    }

    [Fact]
    public async Task Login_returns_access_token_and_sets_secure_refresh_cookie()
    {
        var email = await RegisterAsync();

        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AccessTokenDto>();
        Assert.False(string.IsNullOrEmpty(body!.AccessToken));

        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("qk_refresh=", setCookie, StringComparison.Ordinal);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_with_wrong_password_or_unknown_email_returns_the_same_401()
    {
        var email = await RegisterAsync();

        var wrongPassword = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "Wrong-password-1" });
        var unknownEmail = await _client.PostAsJsonAsync("/api/auth/login", new { email = NewEmail(), password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal("Auth.InvalidCredentials", await ReadProblemCodeAsync(wrongPassword));
        Assert.Equal("Auth.InvalidCredentials", await ReadProblemCodeAsync(unknownEmail));
    }

    [Fact]
    public async Task Account_is_locked_after_five_failed_logins()
    {
        var email = await RegisterAsync();
        for (var i = 0; i < 5; i++)
        {
            await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "Wrong-password-1" });
        }

        // Even the correct password is refused while the account is locked.
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Auth.LockedOut", await ReadProblemCodeAsync(response));
    }

    [Fact]
    public async Task Me_requires_a_valid_access_token()
    {
        var email = await RegisterAsync();
        var (accessToken, _) = await LoginAsync(email);

        var anonymous = await _client.GetAsync("/api/auth/me");
        var authenticated = await SendAsync(HttpMethod.Get, "/api/auth/me", accessToken: accessToken);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);
        var user = await authenticated.Content.ReadFromJsonAsync<UserDto>();
        Assert.Equal(email, user!.Email);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_so_the_old_one_stops_working()
    {
        var (_, firstRefresh) = await LoginAsync(await RegisterAsync());

        var refreshed = await SendAsync(HttpMethod.Post, "/api/auth/refresh", refreshToken: firstRefresh);
        var secondRefresh = ReadRefreshCookie(refreshed);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.NotEqual(firstRefresh, secondRefresh);

        var reused = await SendAsync(HttpMethod.Post, "/api/auth/refresh", refreshToken: firstRefresh);
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_ends_all_sessions_of_the_user()
    {
        var (_, stolenToken) = await LoginAsync(await RegisterAsync());

        // The real user refreshes; then the attacker tries the old (stolen) token.
        var refreshed = await SendAsync(HttpMethod.Post, "/api/auth/refresh", refreshToken: stolenToken);
        var currentToken = ReadRefreshCookie(refreshed);
        await SendAsync(HttpMethod.Post, "/api/auth/refresh", refreshToken: stolenToken);

        // The real user's latest token was revoked too, so both have to log in again.
        var afterReuse = await SendAsync(HttpMethod.Post, "/api/auth/refresh", refreshToken: currentToken);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var (_, refreshToken) = await LoginAsync(await RegisterAsync());

        var logout = await SendAsync(HttpMethod.Post, "/api/auth/logout", refreshToken: refreshToken);
        var refresh = await SendAsync(HttpMethod.Post, "/api/auth/refresh", refreshToken: refreshToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Refresh_without_cookie_returns_401()
    {
        var response = await _client.PostAsync("/api/auth/refresh", content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string NewEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private async Task<string> RegisterAsync()
    {
        var email = NewEmail();
        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        return email;
    }

    private async Task<(string AccessToken, string RefreshToken)> LoginAsync(string email)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<AccessTokenDto>();
        return (body!.AccessToken, ReadRefreshCookie(response));
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string? accessToken = null, string? refreshToken = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (refreshToken is not null)
        {
            request.Headers.Add("Cookie", $"qk_refresh={refreshToken}");
        }

        return await _client.SendAsync(request);
    }

    private static string ReadRefreshCookie(HttpResponseMessage response)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("qk_refresh=", StringComparison.Ordinal));
        return setCookie["qk_refresh=".Length..setCookie.IndexOf(';', StringComparison.Ordinal)];
    }

    private static async Task<string?> ReadProblemCodeAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>();
        return problem?.Code;
    }

    private sealed record UserDto(Guid Id, string Email);

    private sealed record AccessTokenDto(string AccessToken, DateTimeOffset ExpiresAt);

    private sealed record ProblemDto(string? Title, int Status, string? Code);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);
}
