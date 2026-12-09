using Locaccessum.Infrastructure.Auth;

namespace Locaccessum.Api.Common;

public static class CsrfMiddlewareExtensions
{
    public static IApplicationBuilder UseCsrfProtection(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var method = context.Request.Method;
            var isSafeMethod = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
            var hasAuthCookie = context.Request.Cookies.ContainsKey(AuthCookieNames.Token);

            if (hasAuthCookie && !isSafeMethod)
            {
                var cookieToken = context.Request.Cookies[AuthCookieNames.Csrf];
                var headerToken = context.Request.Headers["X-XSRF-TOKEN"].FirstOrDefault();

                if (string.IsNullOrEmpty(cookieToken) || string.IsNullOrEmpty(headerToken) ||
                    !string.Equals(cookieToken, headerToken, StringComparison.Ordinal))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/problem+json";
                    await context.Response.WriteAsJsonAsync(new
                    {
                        type = "about:blank",
                        title = "Forbidden",
                        status = StatusCodes.Status403Forbidden,
                        detail = "Missing or invalid CSRF token.",
                        code = "CSRF_INVALID",
                    });
                    return;
                }
            }

            await next();
        });
}
