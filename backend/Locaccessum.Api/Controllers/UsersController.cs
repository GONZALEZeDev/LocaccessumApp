using Locaccessum.Api.Abstractions;
using Locaccessum.Api.Common;
using Locaccessum.Api.Contracts.Users;
using Locaccessum.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Locaccessum.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UsersController(LocaccessumDbContext db, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = await db.Users.FindAsync(currentUser.Id);

        // The JWT's subject can outlive the row it names (account deleted after the token was
        // issued, or a token forged/replayed for an id that was never real) — treat that as an
        // authentication failure, not a server error.
        if (user is null)
        {
            return ApiProblem.Unauthorized("USER_NOT_FOUND", "Your account no longer exists.");
        }

        return Ok(new UserResponse(user.Id, user.Email, user.DisplayName, user.UserCode, user.CreatedAt));
    }

    [HttpGet("search")]
    [EnableRateLimiting("lookup")]
    public async Task<IActionResult> Search([FromQuery] string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return ApiProblem.Validation("CODE_REQUIRED", "The code query parameter is required.");

        var normalized = code.Trim().ToUpperInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserCode == normalized);

        if (user is null)
        {
            return ApiProblem.NotFound("USER_NOT_FOUND", "No user with that code.");
        }

        return Ok(new UserSummaryResponse(user.Id, user.DisplayName, user.UserCode));
    }
}
