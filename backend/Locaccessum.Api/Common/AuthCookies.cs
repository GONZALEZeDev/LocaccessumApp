using Locaccessum.Infrastructure.Auth;

namespace Locaccessum.Api.Common;

public static class AuthCookies
{
    public static void Set(HttpResponse response, string jwt, bool secure, TimeSpan lifetime)
    {
        var expires = DateTimeOffset.UtcNow.Add(lifetime);

        response.Cookies.Append(AuthCookieNames.Token, jwt, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            Expires = expires,
        });

        var csrfToken = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        response.Cookies.Append(AuthCookieNames.Csrf, csrfToken, new CookieOptions
        {
            HttpOnly = false,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            Expires = expires,
        });
    }

    public static void Clear(HttpResponse response)
    {
        response.Cookies.Delete(AuthCookieNames.Token, new CookieOptions { Path = "/" });
        response.Cookies.Delete(AuthCookieNames.Csrf, new CookieOptions { Path = "/" });
    }
}
