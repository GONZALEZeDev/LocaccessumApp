using Locaccessum.Api.Common;
using Locaccessum.Api.Contracts.Reservations;
using Locaccessum.Domain.Enums;
using Locaccessum.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Locaccessum.Api.Controllers;

[ApiController]
[Route("api/internal/reservations")]
public class InternalReservationsController(LocaccessumDbContext db) : ControllerBase
{
    [HttpGet("upcoming")]
    [Authorize(AuthenticationSchemes = "Internal", Policy = "InternalKey")]
    public async Task<IActionResult> Upcoming([FromQuery] int windowHours = 24)
    {
        var clamped = Math.Clamp(windowHours, 1, 168);
        var now = DateTimeOffset.UtcNow;
        var from = now.AddHours(clamped - 1);
        var to = now.AddHours(clamped + 1);

        var items = await db.Reservations
            .Where(r => r.Status == ReservationStatus.Confirmed
                && r.ReminderSentAt == null
                && r.StartsAt >= from
                && r.StartsAt < to)
            .Select(r => new UpcomingReservationResponse(
                r.Id,
                r.User.Email,
                r.User.DisplayName,
                r.Equipment.Name,
                r.Equipment.Reference,
                r.Equipment.Inventory.Name,
                r.StartsAt,
                r.EndsAt))
            .ToListAsync();

        return Ok(items);
    }

    [HttpPost("{id:guid}/claim-reminder")]
    [Authorize(AuthenticationSchemes = "Internal", Policy = "InternalKey")]
    public async Task<IActionResult> ClaimReminder(Guid id)
    {
        var affected = await db.Reservations
            .Where(r => r.Id == id && r.ReminderSentAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ReminderSentAt, DateTimeOffset.UtcNow));

        if (affected == 1) return NoContent();

        var exists = await db.Reservations.AnyAsync(r => r.Id == id);
        return exists ? Conflict() : ApiProblem.NotFound("RESERVATION_NOT_FOUND", "Reservation not found.");
    }
}
