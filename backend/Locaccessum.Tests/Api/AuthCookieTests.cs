using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Locaccessum.Infrastructure.Auth;
using Locaccessum.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Locaccessum.Tests.Api;

/// <summary>
/// The httpOnly <c>access_token</c> cookie is an additional auth channel for the browser SPA, alongside
/// the Bearer header. Cookie-authenticated mutating requests must carry a matching double-submit
/// <c>X-XSRF-TOKEN</c> header, or they are rejected before reaching any endpoint.
/// </summary>
[Collection("db")]
public class AuthCookieTests(PostgresFixture fx) : IntegrationTest(fx)
{
    const string Password = "Passw0rd!";

    /// <summary>A client that keeps cookies across calls, like a browser would.</summary>
    HttpClient CookieClient() => Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    /// <summary>A client that never stores or sends cookies on its own.</summary>
    HttpClient NoCookieClient() => Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    static Task<HttpResponseMessage> Login(HttpClient client, string email) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

    static IReadOnlyList<string> SetCookies(HttpResponseMessage res) =>
        res.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];

    static string SetCookieFor(HttpResponseMessage res, string name) =>
        SetCookies(res).Single(c => c.StartsWith(name + "=", StringComparison.Ordinal));

    static string CookieValue(string setCookie)
    {
        var pair = setCookie.Split(';')[0];
        return Uri.UnescapeDataString(pair[(pair.IndexOf('=') + 1)..]);
    }

    static bool HasAttribute(string setCookie, string attribute) =>
        setCookie.Split(';').Skip(1).Any(p => p.Trim().Equals(attribute, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public async Task Login_sets_httponly_access_token_cookie_and_non_httponly_csrf_cookie()
    {
        await Register("cookie-login@x.io", Password);

        var res = await Login(NoCookieClient(), "cookie-login@x.io");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenCookie = SetCookieFor(res, AuthCookieNames.Token);
        var csrfCookie = SetCookieFor(res, AuthCookieNames.Csrf);

        HasAttribute(tokenCookie, "httponly").Should().BeTrue();
        HasAttribute(csrfCookie, "httponly").Should().BeFalse();
        tokenCookie.Should().ContainEquivalentOf("samesite=lax");
        csrfCookie.Should().ContainEquivalentOf("samesite=lax");
        // The test server speaks plain HTTP, so Secure tracks Request.IsHttps and must be off here.
        HasAttribute(tokenCookie, "secure").Should().BeFalse();
        CookieValue(csrfCookie).Should().NotBeNullOrEmpty();

        // The token also stays in the JSON body for Bearer-header clients.
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("token").GetString().Should().Be(CookieValue(tokenCookie));
    }

    [Fact]
    public async Task Protected_endpoint_succeeds_with_only_the_cookie_no_Authorization_header()
    {
        await Register("cookie-me@x.io", Password);
        var client = CookieClient();
        (await Login(client, "cookie-me@x.io")).StatusCode.Should().Be(HttpStatusCode.OK);

        client.DefaultRequestHeaders.Authorization.Should().BeNull();
        var res = await client.GetAsync("/api/users/me");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Explicit_Bearer_header_wins_over_the_access_token_cookie()
    {
        var (userAId, _) = await Register("cookie-precedence-a@x.io", Password);
        var (userBId, userBToken) = await Register("cookie-precedence-b@x.io", Password);

        // The client's cookie jar holds user A's access_token and XSRF-TOKEN cookies...
        var client = CookieClient();
        var login = await Login(client, "cookie-precedence-a@x.io");
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookieFor(login, AuthCookieNames.Token).Should().NotBeNull();
        SetCookieFor(login, AuthCookieNames.Csrf).Should().NotBeNull();

        // ...but the request also carries an explicit Bearer header for user B.
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userBToken);
        var res = await client.GetAsync("/api/users/me");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("userId").GetGuid().Should().Be(userBId);
        body.GetProperty("userId").GetGuid().Should().NotBe(userAId);
        body.GetProperty("email").GetString().Should().Be("cookie-precedence-b@x.io");
    }

    [Fact]
    public async Task Mutating_request_with_cookie_but_no_csrf_header_is_rejected()
    {
        await Register("cookie-nocsrf@x.io", Password);
        var client = CookieClient();
        (await Login(client, "cookie-nocsrf@x.io")).StatusCode.Should().Be(HttpStatusCode.OK);

        var res = await client.PostAsJsonAsync("/api/inventories", new { name = "Atelier", description = "Outils" });

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().Should().Be("CSRF_INVALID");
    }

    [Fact]
    public async Task Mutating_request_with_cookie_and_wrong_csrf_header_is_rejected()
    {
        await Register("cookie-badcsrf@x.io", Password);
        var client = CookieClient();
        (await Login(client, "cookie-badcsrf@x.io")).StatusCode.Should().Be(HttpStatusCode.OK);

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/inventories")
        {
            Content = JsonContent.Create(new { name = "Atelier", description = "Outils" }),
        };
        req.Headers.Add("X-XSRF-TOKEN", "attacker-guess");
        var res = await client.SendAsync(req);

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().Should().Be("CSRF_INVALID");
    }

    [Fact]
    public async Task Mutating_request_with_matching_csrf_header_succeeds()
    {
        await Register("cookie-csrf-ok@x.io", Password);
        var client = CookieClient();
        var login = await Login(client, "cookie-csrf-ok@x.io");
        var csrf = CookieValue(SetCookieFor(login, AuthCookieNames.Csrf));

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/inventories")
        {
            Content = JsonContent.Create(new { name = "Atelier", description = "Outils" }),
        };
        req.Headers.Add("X-XSRF-TOKEN", csrf);
        var res = await client.SendAsync(req);

        res.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Logout_clears_both_cookies()
    {
        var res = await NoCookieClient().PostAsync("/api/auth/logout", null);

        res.StatusCode.Should().Be(HttpStatusCode.NoContent);
        foreach (var name in new[] { AuthCookieNames.Token, AuthCookieNames.Csrf })
        {
            var setCookie = SetCookieFor(res, name);
            CookieValue(setCookie).Should().BeEmpty();
            setCookie.Should().ContainEquivalentOf("expires=Thu, 01 Jan 1970");
        }
    }

    [Fact]
    public async Task Logout_with_cookie_session_requires_csrf_and_then_ends_the_session()
    {
        await Register("cookie-logout@x.io", Password);
        var client = CookieClient();
        var login = await Login(client, "cookie-logout@x.io");
        var csrf = CookieValue(SetCookieFor(login, AuthCookieNames.Csrf));

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        req.Headers.Add("X-XSRF-TOKEN", csrf);
        (await client.SendAsync(req)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetAsync("/api/users/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Expired_cookie_token_is_rejected_with_401()
    {
        var (userId, validToken) = await Register("cookie-expired@x.io", Password);

        // Control: the same manually-attached Cookie header with a valid token is accepted, so the
        // 401 below is about expiry and not about the cookie being ignored.
        var control = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        control.Headers.Add("Cookie", $"{AuthCookieNames.Token}={validToken}");
        (await NoCookieClient().SendAsync(control)).StatusCode.Should().Be(HttpStatusCode.OK);

        var jwt = Factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var handler = new JwtSecurityTokenHandler();
        var expired = handler.WriteToken(handler.CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())]),
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            NotBefore = DateTime.UtcNow.AddHours(-2),
            IssuedAt = DateTime.UtcNow.AddHours(-2),
            // Well past the 1-minute ClockSkew allowed by the bearer handler.
            Expires = DateTime.UtcNow.AddMinutes(-10),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret)), SecurityAlgorithms.HmacSha256),
        }));

        var req = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        req.Headers.Add("Cookie", $"{AuthCookieNames.Token}={expired}");
        var res = await NoCookieClient().SendAsync(req);

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
