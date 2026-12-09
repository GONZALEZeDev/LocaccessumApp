using System.Security.Claims;
using System.Threading.RateLimiting;
using Locaccessum.Api.Abstractions;
using Locaccessum.Api.Authorization;
using Locaccessum.Api.Common;
using Locaccessum.Api.Services;
using Locaccessum.Domain.Enums;
using Locaccessum.Infrastructure;
using Locaccessum.Infrastructure.Auth;
using Locaccessum.Infrastructure.Identity;
using Locaccessum.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ReservationBookingService>();
builder.Services.AddScoped<InventoryRoleHandler>();
builder.Services.AddScoped<IAuthorizationHandler>(sp => sp.GetRequiredService<InventoryRoleHandler>());
builder.Services.AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, InternalApiKeyAuthHandler>("Internal", configureOptions: null);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(InventoryPolicies.Member, p => p.Requirements.Add(new InventoryRoleRequirement(MembershipRole.Member)))
    .AddPolicy(InventoryPolicies.Admin, p => p.Requirements.Add(new InventoryRoleRequirement(MembershipRole.Admin)))
    .AddPolicy(InventoryPolicies.Owner, p => p.Requirements.Add(new InventoryRoleRequirement(MembershipRole.Owner)))
    .AddPolicy("InternalKey", p => p.AddAuthenticationSchemes("Internal").RequireClaim(ClaimTypes.Role, "internal"));
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration["Cors:FrontOrigin"] ?? "http://localhost:5173")
    .AllowAnyHeader()
    .AllowAnyMethod()
    // Lets the SPA's cross-origin fetches carry the httpOnly auth cookie. Safe only because the
    // origin above is an explicit allow-list entry, never a wildcard.
    .AllowCredentials()));
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks().AddCheck<Locaccessum.Api.HealthChecks.DatabaseHealthCheck>("postgres");

// Throttles unauthenticated credential-guessing against login/register: 10 attempts per client per
// minute, shared between the two routes so one can't be used to dodge the other's limit. Keyed by
// remote IP — if this ever sits behind a reverse proxy, that proxy's forwarded-for header needs to
// be wired up (app.UseForwardedHeaders) for the key to reflect the real client instead of the proxy.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.ContentType = "application/problem+json";
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            type = "https://tools.ietf.org/html/rfc9110#section-15.5.20",
            title = "Too Many Requests",
            status = StatusCodes.Status429TooManyRequests,
            detail = "Too many attempts. Please wait before retrying.",
            code = "RATE_LIMITED",
        }, ct);
    };
    options.AddPolicy("auth", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        }));
    options.AddPolicy("lookup", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        // The JWT handler runs with MapInboundClaims = false, so the subject is the raw "sub" claim,
        // not ClaimTypes.NameIdentifier (see CurrentUser, which reads "sub" the same way).
        partitionKey: httpContext.User.FindFirstValue("sub") ?? "anonymous",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        }));
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<LocaccessumDbContext>();
    db.Database.Migrate();

    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
    var codes = scope.ServiceProvider.GetRequiredService<IUserCodeGenerator>();
    await DbSeeder.SeedAsync(db, hasher, codes);
}

app.UseExceptionHandler();
app.UseSecurityHeaders();
app.UseCors();
// Double-submit CSRF check for cookie-authenticated mutating requests. Bearer-header-only requests
// carry no access_token cookie and pass straight through.
app.UseCsrfProtection();
app.UseAuthentication();
app.UseAuthorization();
// After authentication so the "lookup" policy can partition on the user id, and after authorization
// so unauthenticated 401s are not counted against any bucket.
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

public partial class Program;
