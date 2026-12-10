
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.DTOs.DeliveryTracking;
using WMS.API.Models;

namespace WMS.API.Controllers;

[ApiController]
[Route("api/delivery-tracking")]
public class DeliveryTrackingController : ControllerBase
{
    private readonly WmsDbContext _context;
    private readonly ILogger<DeliveryTrackingController> _logger;

    public DeliveryTrackingController(
        WmsDbContext context,
        ILogger<DeliveryTrackingController> logger)
    {
        _context = context;
        _logger = logger;
    }

    // =============================================
    // GET: api/delivery-tracking/dispatch/{dispatchId}
    // =============================================

    [Authorize(Policy = "Permission:outbound.view")]
    [HttpGet("dispatch/{dispatchId:long}")]
    public async Task<IActionResult> GetTrackingHistory(long dispatchId)
    {
        var dispatchExists = await _context.Dispatches
            .AnyAsync(x => x.DispatchId == dispatchId);

        if (!dispatchExists)
        {
            return NotFound(new
            {
                message = "Dispatch not found."
            });
        }

        var events = await _context.DeliveryTrackingEvents
            .AsNoTracking()
            .Include(x => x.Dispatch)
            .Include(x => x.RecordedByNavigation)
            .Where(x => x.DispatchId == dispatchId)
            .OrderByDescending(x => x.EventAt)
            .ThenByDescending(x => x.DeliveryTrackingEventId)
            .ToListAsync();

        return Ok(events.Select(MapEvent));
    }

    // =============================================
    // GET: api/delivery-tracking/event/{id}
    // =============================================

    [Authorize(Policy = "Permission:outbound.view")]
    [HttpGet("event/{id:long}")]
    public async Task<IActionResult> GetTrackingEvent(long id)
    {
        var trackingEvent = await GetEventQuery()
            .FirstOrDefaultAsync(x =>
                x.DeliveryTrackingEventId == id);

        if (trackingEvent == null)
        {
            return NotFound(new
            {
                message = "Tracking event not found."
            });
        }

        return Ok(MapEvent(trackingEvent));
    }

    // =============================================
    // POST: api/delivery-tracking/dispatch/{dispatchId}
    // =============================================

    [Authorize(Policy = "Permission:outbound.ship")]
    [HttpPost("dispatch/{dispatchId:long}")]
    public async Task<IActionResult> CreateTrackingEvent(
        long dispatchId,
        [FromBody] CreateDeliveryTrackingEventDto dto)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            var dispatch = await _context.Dispatches
                .FirstOrDefaultAsync(x =>
                    x.DispatchId == dispatchId);

            if (dispatch == null)
            {
                return NotFound(new
                {
                    message = "Dispatch not found."
                });
            }

            var newStatus = dto.Status.Trim().ToUpperInvariant();

            var allowedTransitions = new Dictionary<string, string[]>
            {
                ["DISPATCHED"] = new[]
                {
                    "IN_TRANSIT"
                },

                ["IN_TRANSIT"] = new[]
                {
                    "OUT_FOR_DELIVERY",
                    "DELIVERED",
                    "DELIVERY_FAILED"
                },

                ["OUT_FOR_DELIVERY"] = new[]
                {
                    "DELIVERED",
                    "DELIVERY_FAILED"
                },

                ["DELIVERY_FAILED"] = new[]
                {
                    "IN_TRANSIT",
                    "OUT_FOR_DELIVERY"
                }
            };

            if (!allowedTransitions.TryGetValue(
                    dispatch.Status,
                    out var allowedStatuses) ||
                !allowedStatuses.Contains(newStatus))
            {
                return BadRequest(new
                {
                    message =
                        $"Cannot change shipment status from {dispatch.Status} to {newStatus}."
                });
            }

            if (dto.RecordedBy.HasValue)
            {
                var userExists = await _context.AppUsers
                    .AnyAsync(x =>
                        x.UserId == dto.RecordedBy.Value &&
                        x.IsActive);

                if (!userExists)
                {
                    return BadRequest(new
                    {
                        message =
                            "The selected user does not exist or is inactive."
                    });
                }
            }

            var eventAt = dto.EventAt ?? DateTime.UtcNow;

            if (eventAt > DateTime.UtcNow.AddMinutes(5))
            {
                return BadRequest(new
                {
                    message = "Tracking event time cannot be in the future."
                });
            }

            var trackingEvent = new DeliveryTrackingEvent
            {
                DispatchId = dispatchId,
                Status = newStatus,
                Location = dto.Location?.Trim(),
                Description = dto.Description?.Trim(),
                EventAt = eventAt,
                RecordedBy = dto.RecordedBy,
                CreatedAt = DateTime.UtcNow
            };

            _context.DeliveryTrackingEvents.Add(trackingEvent);

            // Synchronize dispatch status.
            dispatch.Status = newStatus;

            if (newStatus == "DELIVERED")
            {
                dispatch.DeliveredAt = eventAt;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            var createdEvent = await GetEventQuery()
                .FirstOrDefaultAsync(x =>
                    x.DeliveryTrackingEventId ==
                    trackingEvent.DeliveryTrackingEventId);

            return CreatedAtAction(
                nameof(GetTrackingEvent),
                new { id = trackingEvent.DeliveryTrackingEventId },
                MapEvent(createdEvent!));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(
                ex,
                "Error recording tracking event for dispatch {DispatchId}",
                dispatchId);

            return StatusCode(500, new
            {
                message =
                    "An error occurred while recording the tracking event."
            });
        }
    }

    // =============================================
    // PRIVATE QUERY
    // =============================================

    private IQueryable<DeliveryTrackingEvent> GetEventQuery()
    {
        return _context.DeliveryTrackingEvents
            .AsNoTracking()
            .Include(x => x.Dispatch)
            .Include(x => x.RecordedByNavigation);
    }

    // =============================================
    // RESPONSE MAPPER
    // =============================================

    private static DeliveryTrackingEventResponseDto MapEvent(
        DeliveryTrackingEvent trackingEvent)
    {
        return new DeliveryTrackingEventResponseDto
        {
            DeliveryTrackingEventId =
                trackingEvent.DeliveryTrackingEventId,

            DispatchId = trackingEvent.DispatchId,

            DispatchNumber =
                trackingEvent.Dispatch.DispatchNumber,

            Status = trackingEvent.Status,

            Location = trackingEvent.Location,

            Description = trackingEvent.Description,

            EventAt = trackingEvent.EventAt,

            RecordedBy = trackingEvent.RecordedBy,

            RecordedByName =
                trackingEvent.RecordedByNavigation?.FullName,

            CreatedAt = trackingEvent.CreatedAt
        };
    }
}
