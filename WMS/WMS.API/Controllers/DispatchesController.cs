
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.DTOs.Dispatches;
using WMS.API.Models;

namespace WMS.API.Controllers;

[ApiController]
[Route("api/dispatches")]
public class DispatchesController : ControllerBase
{
    private readonly WmsDbContext _context;
    private readonly ILogger<DispatchesController> _logger;

    public DispatchesController(
        WmsDbContext context,
        ILogger<DispatchesController> logger)
    {
        _context = context;
        _logger = logger;
    }

    // =============================================
    // GET: api/dispatches
    // =============================================

    [Authorize(Policy = "Permission:outbound.view")]
    [HttpGet]
    public async Task<IActionResult> GetDispatches(
        [FromQuery] string? status = null)
    {
        var query = GetDispatchQuery();

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(x =>
                x.Status.ToUpper() == status.Trim().ToUpper());
        }

        var dispatches = await query
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();

        return Ok(dispatches.Select(MapDispatch));
    }

    // =============================================
    // GET: api/dispatches/{id}
    // =============================================

    [Authorize(Policy = "Permission:outbound.view")]
    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetDispatch(long id)
    {
        var dispatch = await GetDispatchQuery()
            .FirstOrDefaultAsync(x => x.DispatchId == id);

        if (dispatch == null)
            return NotFound(new { message = "Dispatch not found." });

        return Ok(MapDispatch(dispatch));
    }

    // =============================================
    // POST: api/dispatches/packing-tasks/{packingTaskId}
    // =============================================

    [Authorize(Policy = "Permission:outbound.ship")]
    [HttpPost("packing-tasks/{packingTaskId:long}")]
    public async Task<IActionResult> CreateDispatch(
        long packingTaskId,
        [FromBody] CreateDispatchDto dto)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            var packingTask = await _context.PackingTasks
                .Include(x => x.PickingTask)
                    .ThenInclude(x => x.SalesOrder)
                .Include(x => x.PackingTaskLines)
                .FirstOrDefaultAsync(x =>
                    x.PackingTaskId == packingTaskId);

            if (packingTask == null)
                return NotFound(new { message = "Packing task not found." });

            if (!await WarehouseSupportsProcessAsync(
                    packingTask.PickingTask.SalesOrder.WarehouseId, "SHIPPING"))
            {
                await transaction.RollbackAsync();
                return BadRequest(new
                {
                    message = "Shipping is not enabled for the packing task's warehouse."
                });
            }

            if (packingTask.Status != "COMPLETED")
            {
                return BadRequest(new
                {
                    message = "Only completed packing tasks can be dispatched."
                });
            }

            var existingDispatch = await _context.Dispatches
                .AnyAsync(x => x.PackingTaskId == packingTaskId);

            if (existingDispatch)
            {
                return Conflict(new
                {
                    message = "A dispatch record already exists for this packing task."
                });
            }

            if (packingTask.PackingTaskLines.Count == 0 ||
                packingTask.PackingTaskLines.Any(x =>
                    x.Status != "PACKED" ||
                    x.QuantityPacked != x.QuantityToPack))
            {
                return BadRequest(new
                {
                    message = "All packing lines must be fully packed before dispatch."
                });
            }

            if (dto.DispatchedBy.HasValue)
            {
                var userExists = await _context.AppUsers
                    .AnyAsync(x =>
                        x.UserId == dto.DispatchedBy.Value &&
                        x.IsActive);

                if (!userExists)
                {
                    return BadRequest(new
                    {
                        message = "The selected dispatch user does not exist or is inactive."
                    });
                }
            }

            var dispatch = new Dispatch
            {
                PackingTaskId = packingTaskId,
                Status = "READY",
                CarrierName = dto.CarrierName?.Trim(),
                TrackingNumber = dto.TrackingNumber?.Trim(),
                VehicleNumber = dto.VehicleNumber?.Trim(),
                DriverName = dto.DriverName?.Trim(),
                DriverContactNumber = dto.DriverContactNumber?.Trim(),
                DispatchedBy = dto.DispatchedBy,
                CreatedAt = DateTime.UtcNow,
                Remarks = dto.Remarks?.Trim()
            };

            _context.Dispatches.Add(dispatch);

            await _context.SaveChangesAsync();

            dispatch.DispatchNumber =
                $"DISP-{DateTime.UtcNow:yyyyMMdd}-{dispatch.DispatchId:D6}";

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            var createdDispatch = await GetDispatchQuery()
                .FirstOrDefaultAsync(x =>
                    x.DispatchId == dispatch.DispatchId);

            return CreatedAtAction(
                nameof(GetDispatch),
                new { id = dispatch.DispatchId },
                MapDispatch(createdDispatch!));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(
                ex,
                "Error creating dispatch for packing task {PackingTaskId}",
                packingTaskId);

            return StatusCode(500, new
            {
                message = "An error occurred while creating the dispatch."
            });
        }
    }

    // =============================================
    // PUT: api/dispatches/{id}/status
    // =============================================

    [Authorize(Policy = "Permission:outbound.ship")]
    [HttpPut("{id:long}/status")]
    public async Task<IActionResult> UpdateDispatchStatus(
        long id,
        [FromBody] UpdateDispatchStatusDto dto)
    {
        var dispatch = await _context.Dispatches
            .Include(x => x.PackingTask)
                .ThenInclude(x => x.PickingTask)
                    .ThenInclude(x => x.SalesOrder)
            .FirstOrDefaultAsync(x => x.DispatchId == id);

        if (dispatch == null)
            return NotFound(new { message = "Dispatch not found." });

        if (!await WarehouseSupportsProcessAsync(
                dispatch.PackingTask.PickingTask.SalesOrder.WarehouseId, "SHIPPING"))
        {
            return BadRequest(new
            {
                message = "Shipping is not enabled for the dispatch's warehouse."
            });
        }

        var newStatus = dto.Status.Trim().ToUpper();

        var allowedTransitions = new Dictionary<string, string[]>
        {
            ["READY"] = new[] { "DISPATCHED", "CANCELLED" },
            ["DISPATCHED"] = new[] { "IN_TRANSIT", "DELIVERED" },
            ["IN_TRANSIT"] = new[] { "DELIVERED" }
        };

        if (!allowedTransitions.TryGetValue(
                dispatch.Status, out var allowedStatuses) ||
            !allowedStatuses.Contains(newStatus))
        {
            return BadRequest(new
            {
                message = $"Cannot change dispatch status from {dispatch.Status} to {newStatus}."
            });
        }

        if (newStatus == "DISPATCHED")
            dispatch.DispatchedAt = DateTime.UtcNow;

        if (newStatus == "DELIVERED")
            dispatch.DeliveredAt = DateTime.UtcNow;

        dispatch.Status = newStatus;

        if (!string.IsNullOrWhiteSpace(dto.TrackingNumber))
            dispatch.TrackingNumber = dto.TrackingNumber.Trim();

        if (!string.IsNullOrWhiteSpace(dto.Remarks))
        {
            dispatch.Remarks = string.IsNullOrWhiteSpace(dispatch.Remarks)
                ? dto.Remarks.Trim()
                : $"{dispatch.Remarks}\n{dto.Remarks.Trim()}";
        }

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Dispatch status updated successfully.",
            dispatchId = dispatch.DispatchId,
            dispatchNumber = dispatch.DispatchNumber,
            status = dispatch.Status,
            dispatchedAt = dispatch.DispatchedAt,
            deliveredAt = dispatch.DeliveredAt
        });
    }

    // =============================================
    // PRIVATE QUERY
    // =============================================

    private Task<bool> WarehouseSupportsProcessAsync(long warehouseId, string processCode)
    {
        return _context.WarehouseProcessAssignments
            .AnyAsync(a =>
                a.WarehouseId == warehouseId &&
                a.Process.ProcessCode == processCode &&
                a.Process.IsActive);
    }

    private IQueryable<Dispatch> GetDispatchQuery()
    {
        return _context.Dispatches
            .AsNoTracking()
            .Include(x => x.PackingTask)
                .ThenInclude(x => x.PickingTask)
                    .ThenInclude(x => x.SalesOrder)
            .Include(x => x.DispatchedByNavigation);
    }

    // =============================================
    // RESPONSE MAPPER
    // =============================================

    private static DispatchResponseDto MapDispatch(Dispatch dispatch)
    {
        return new DispatchResponseDto
        {
            DispatchId = dispatch.DispatchId,
            DispatchNumber = dispatch.DispatchNumber,

            PackingTaskId = dispatch.PackingTaskId,
            PackingTaskNumber =
                dispatch.PackingTask.PackingTaskNumber,

            PickingTaskId =
                dispatch.PackingTask.PickingTask.PickingTaskId,

            PickingTaskNumber =
                dispatch.PackingTask.PickingTask.PickingTaskNumber,

            SalesOrderId =
                dispatch.PackingTask.PickingTask.SalesOrder.SalesOrderId,

            SalesOrderNumber =
                dispatch.PackingTask.PickingTask.SalesOrder.SalesOrderNumber,

            Status = dispatch.Status,

            CarrierName = dispatch.CarrierName,
            TrackingNumber = dispatch.TrackingNumber,
            VehicleNumber = dispatch.VehicleNumber,
            DriverName = dispatch.DriverName,
            DriverContactNumber = dispatch.DriverContactNumber,

            CreatedAt = dispatch.CreatedAt,
            DispatchedAt = dispatch.DispatchedAt,
            DeliveredAt = dispatch.DeliveredAt,

            DispatchedBy = dispatch.DispatchedBy,

            DispatchedByName =
                dispatch.DispatchedByNavigation?.FullName,

            Remarks = dispatch.Remarks
        };
    }
}
