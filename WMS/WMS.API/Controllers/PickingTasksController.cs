
using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.DTOs.PickingTasks;
using WMS.API.Models;
using WMS.API.Services;

namespace WMS.API.Controllers;

[Route("api/picking-tasks")]
[ApiController]
public class PickingTasksController : ControllerBase
{
    private const string SalesOrderReferenceType = "SALES_ORDER";

    private readonly WmsDbContext _context;
    private readonly ILogger<PickingTasksController> _logger;
    private readonly WarehouseProcessService _warehouseProcessService;

    public PickingTasksController(
        WmsDbContext context,
        ILogger<PickingTasksController> logger,
        WarehouseProcessService warehouseProcessService)
    {
        _context = context;
        _logger = logger;
        _warehouseProcessService = warehouseProcessService;
    }

    // GET: api/picking-tasks
    [Authorize(Policy = "Permission:outbound.view")]
    [HttpGet]
    public async Task<IActionResult> GetPickingTasks(
        [FromQuery] string? status = null,
        [FromQuery] long? salesOrderId = null)
    {
        var query = _context.PickingTasks
            .AsNoTracking()
            .Include(t => t.SalesOrder)
            .Include(t => t.AssignedToNavigation)
            .Include(t => t.PickingTaskLines)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(t => t.Status == status.ToUpper());
        }

        if (salesOrderId.HasValue)
        {
            query = query.Where(t => t.SalesOrderId == salesOrderId.Value);
        }

        var tasks = await query
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new
            {
                t.PickingTaskId,
                t.PickingTaskNumber,
                t.SalesOrderId,
                SalesOrderNumber = t.SalesOrder.SalesOrderNumber,
                t.AssignedTo,
                AssignedToName = t.AssignedToNavigation != null
                    ? t.AssignedToNavigation.FullName
                    : null,
                t.Status,
                t.CreatedAt,
                t.StartedAt,
                t.CompletedAt,
                TotalLines = t.PickingTaskLines.Count,
                TotalQuantityToPick = t.PickingTaskLines
                    .Sum(l => (decimal?)l.QuantityToPick) ?? 0,
                TotalQuantityPicked = t.PickingTaskLines
                    .Sum(l => (decimal?)l.QuantityPicked) ?? 0
            })
            .ToListAsync();

        return Ok(tasks);
    }

    // GET: api/picking-tasks/1
    [Authorize(Policy = "Permission:outbound.view")]
    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetPickingTask(long id)
    {
        var task = await _context.PickingTasks
            .AsNoTracking()
            .Include(t => t.SalesOrder)
            .Include(t => t.AssignedToNavigation)
            .Include(t => t.PickingTaskLines)
                .ThenInclude(l => l.Reservation)
                    .ThenInclude(r => r.Lot)
                        .ThenInclude(l => l.Item)
            .Include(t => t.PickingTaskLines)
                .ThenInclude(l => l.Reservation)
                    .ThenInclude(r => r.Bin)
            .Include(t => t.PickingTaskLines)
                .ThenInclude(l => l.PickedByNavigation)
            .FirstOrDefaultAsync(t => t.PickingTaskId == id);

        if (task == null)
        {
            return NotFound(new
            {
                message = "Picking task not found."
            });
        }

        return Ok(MapTask(task));
    }

    // POST: api/picking-tasks/sales-orders/1
    // Generate a picking task from active sales order reservations.
    [Authorize(Policy = "Permission:outbound.pick")]
    [HttpPost("sales-orders/{salesOrderId:long}")]
    public async Task<IActionResult> CreatePickingTask(
        long salesOrderId,
        [FromBody] CreatePickingTaskDto dto)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        try
        {
            var order = await _context.SalesOrders
                .Include(s => s.SalesOrderLines)
                    .ThenInclude(l => l.Item)
                .FirstOrDefaultAsync(s =>
                    s.SalesOrderId == salesOrderId);

            if (order == null)
            {
                await transaction.RollbackAsync();

                return NotFound(new
                {
                    message = "Sales order not found."
                });
            }

            if (!await _warehouseProcessService.WarehouseSupportsProcessAsync(
                    order.WarehouseId, "PICKING"))
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Picking is not enabled for the sales order's warehouse."
                });
            }

            if (order.Status != "ALLOCATED")
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Only allocated sales orders can generate picking tasks.",
                    currentStatus = order.Status
                });
            }

            if (order.SalesOrderLines.Count == 0)
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "The sales order has no item lines."
                });
            }

            if (dto.AssignedTo.HasValue)
            {
                var pickerExists = await _context.AppUsers
                    .AnyAsync(u =>
                        u.UserId == dto.AssignedTo.Value &&
                        u.IsActive);

                if (!pickerExists)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "The assigned picker does not exist or is inactive."
                    });
                }
            }

            // Reservations do not contain a SalesOrderLineId.
            // Therefore, duplicate item lines cannot safely be mapped
            // to individual picking lines without changing allocation.
            var duplicateItems = order.SalesOrderLines
                .GroupBy(l => l.ItemId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicateItems.Count > 0)
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "This sales order contains duplicate item lines. Combine duplicate item lines before generating a picking task.",
                    duplicateItemIds = duplicateItems
                });
            }

            var existingTask = await _context.PickingTasks
                .AnyAsync(t =>
                    t.SalesOrderId == salesOrderId &&
                    t.Status != "CANCELLED");

            if (existingTask)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message = "A picking task already exists for this sales order."
                });
            }

            var reservations = await _context.InventoryReservations
                .Where(r =>
                    r.ReferenceType == SalesOrderReferenceType &&
                    r.ReferenceId == salesOrderId &&
                    r.Status == "ACTIVE")
                .Include(r => r.Lot)
                    .ThenInclude(l => l.Item)
                .ToListAsync();

            if (reservations.Count == 0)
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "No active inventory reservations were found for this sales order."
                });
            }

            var orderLinesByItem = order.SalesOrderLines
                .ToDictionary(l => l.ItemId);

            foreach (var reservation in reservations)
            {
                if (!orderLinesByItem.ContainsKey(reservation.Lot.ItemId))
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "A reservation references an item that does not belong to this sales order.",
                        reservationId = reservation.ReservationId,
                        itemId = reservation.Lot.ItemId
                    });
                }

                if (reservation.ReservedQuantity <= 0)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "An active reservation has an invalid reserved quantity.",
                        reservationId = reservation.ReservationId
                    });
                }
            }

            // Ensure every sales order item has an active reservation.
            var reservedItemIds = reservations
                .Select(r => r.Lot.ItemId)
                .Distinct()
                .ToHashSet();

            var unreservedItems = order.SalesOrderLines
                .Where(l => !reservedItemIds.Contains(l.ItemId))
                .Select(l => new
                {
                    l.ItemId,
                    l.Item.ItemCode,
                    l.Item.ItemName
                })
                .ToList();

            if (unreservedItems.Count > 0)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message = "Some sales order items do not have active reservations.",
                    unreservedItems
                });
            }

            var task = new PickingTask
            {
                SalesOrderId = salesOrderId,
                AssignedTo = dto.AssignedTo,
                Status = "PENDING",
                CreatedAt = DateTime.UtcNow,
                Remarks = dto.Remarks
            };

            _context.PickingTasks.Add(task);

            foreach (var reservation in reservations)
            {
                var salesOrderLine =
                    orderLinesByItem[reservation.Lot.ItemId];

                task.PickingTaskLines.Add(new PickingTaskLine
                {
                    ReservationId = reservation.ReservationId,
                    SalesOrderLineId =
                        salesOrderLine.SalesOrderLineId,
                    QuantityToPick = reservation.ReservedQuantity,
                    QuantityPicked = 0,
                    Status = "PENDING"
                });
            }

            await _context.SaveChangesAsync();

            task.PickingTaskNumber =
                $"PICK-{DateTime.UtcNow:yyyyMMdd}-{task.PickingTaskId:D6}";

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return CreatedAtAction(
                nameof(GetPickingTask),
                new { id = task.PickingTaskId },
                new
                {
                    message = "Picking task successfully created.",
                    pickingTaskId = task.PickingTaskId,
                    pickingTaskNumber = task.PickingTaskNumber,
                    salesOrderId = task.SalesOrderId,
                    status = task.Status,
                    totalLines = task.PickingTaskLines.Count,
                    totalQuantityToPick = task.PickingTaskLines
                        .Sum(l => l.QuantityToPick)
                });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(
                ex,
                "Error creating picking task for sales order {SalesOrderId}",
                salesOrderId);

            return StatusCode(500, new
            {
                message = "An error occurred while creating the picking task."
            });
        }
    }

    // PUT: api/picking-tasks/1/start
    [Authorize(Policy = "Permission:outbound.pick")]
    [HttpPut("{id:long}/start")]
    public async Task<IActionResult> StartPickingTask(long id)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        try
        {
            var task = await _context.PickingTasks
                .Include(t => t.SalesOrder)
                .FirstOrDefaultAsync(t => t.PickingTaskId == id);

            if (task == null)
            {
                await transaction.RollbackAsync();

                return NotFound(new
                {
                    message = "Picking task not found."
                });
            }

            if (!await _warehouseProcessService.WarehouseSupportsProcessAsync(
                    task.SalesOrder.WarehouseId, "PICKING"))
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Picking is not enabled for the sales order's warehouse."
                });
            }

            if (task.Status != "PENDING")
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Only pending picking tasks can be started.",
                    currentStatus = task.Status
                });
            }

            if (task.AssignedTo.HasValue)
            {
                var currentUserId = GetCurrentUserId();

                if (currentUserId.HasValue &&
                    currentUserId.Value != task.AssignedTo.Value)
                {
                    await transaction.RollbackAsync();

                    return Forbid();
                }
            }

            var hasLines = await _context.PickingTaskLines
                .AnyAsync(l => l.PickingTaskId == id);

            if (!hasLines)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message = "The picking task has no lines."
                });
            }

            task.Status = "IN_PROGRESS";
            task.StartedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = "Picking task started.",
                task.PickingTaskId,
                task.PickingTaskNumber,
                task.Status,
                task.StartedAt
            });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(
                ex,
                "Error starting picking task {PickingTaskId}",
                id);

            return StatusCode(500, new
            {
                message = "An error occurred while starting the picking task."
            });
        }
    }

    // PUT: api/picking-tasks/1/lines/10/confirm
    [Authorize(Policy = "Permission:outbound.pick")]
    [HttpPut("{id:long}/lines/{lineId:long}/confirm")]
    public async Task<IActionResult> ConfirmPicking(
        long id,
        long lineId,
        [FromBody] ConfirmPickingDto dto)
    {
        if (dto.QuantityPicked <= 0)
        {
            return BadRequest(new
            {
                message = "Picked quantity must be greater than zero."
            });
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        try
        {
            var task = await _context.PickingTasks
                .Include(t => t.SalesOrder)
                .FirstOrDefaultAsync(t => t.PickingTaskId == id);

            if (task == null)
            {
                await transaction.RollbackAsync();

                return NotFound(new
                {
                    message = "Picking task not found."
                });
            }

            if (!await _warehouseProcessService.WarehouseSupportsProcessAsync(
                    task.SalesOrder.WarehouseId, "PICKING"))
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Picking is not enabled for the sales order's warehouse."
                });
            }

            if (task.Status != "IN_PROGRESS")
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "The picking task must be IN_PROGRESS before confirming picked quantities.",
                    currentStatus = task.Status
                });
            }

            var line = await _context.PickingTaskLines
                .Include(l => l.Reservation)
                    .ThenInclude(r => r.Lot)
                .FirstOrDefaultAsync(l =>
                    l.PickingTaskLineId == lineId &&
                    l.PickingTaskId == id);

            if (line == null)
            {
                await transaction.RollbackAsync();

                return NotFound(new
                {
                    message = "Picking task line not found."
                });
            }

            if (line.Status == "PICKED")
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "This picking line has already been completed."
                });
            }

            if (line.Reservation.Status != "ACTIVE" ||
                line.Reservation.ReferenceType != SalesOrderReferenceType ||
                line.Reservation.ReferenceId != task.SalesOrderId)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message = "The inventory reservation is no longer active or does not belong to this sales order.",
                    reservationId = line.ReservationId
                });
            }

            var remainingQuantity =
                line.QuantityToPick - line.QuantityPicked;

            if (dto.QuantityPicked > remainingQuantity)
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Picked quantity cannot exceed the remaining quantity to pick.",
                    quantityToPick = line.QuantityToPick,
                    quantityAlreadyPicked = line.QuantityPicked,
                    remainingQuantity,
                    submittedQuantity = dto.QuantityPicked
                });
            }

            var currentUserId = GetCurrentUserId();

            line.QuantityPicked += dto.QuantityPicked;
            line.PickedAt = DateTime.UtcNow;
            line.PickedBy = currentUserId;
            line.Remarks = dto.Remarks;

            if (line.QuantityPicked == line.QuantityToPick)
            {
                line.Status = "PICKED";
            }
            else
            {
                line.Status = "PENDING";
            }

            var allLines = await _context.PickingTaskLines
                .Where(l => l.PickingTaskId == id)
                .ToListAsync();

            var allLinesPicked = allLines.All(l =>
                l.PickingTaskLineId == line.PickingTaskLineId
                    ? line.QuantityPicked >= l.QuantityToPick
                    : l.QuantityPicked >= l.QuantityToPick);

            if (allLinesPicked)
            {
                task.Status = "COMPLETED";
                task.CompletedAt = DateTime.UtcNow;

                task.SalesOrder.Status = "PICKED";
                task.SalesOrder.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = allLinesPicked
                    ? "Picking task completed successfully."
                    : "Picked quantity successfully recorded.",
                pickingTaskId = task.PickingTaskId,
                pickingTaskNumber = task.PickingTaskNumber,
                taskStatus = task.Status,
                salesOrderStatus = task.SalesOrder.Status,
                lineId = line.PickingTaskLineId,
                lineStatus = line.Status,
                line.QuantityToPick,
                line.QuantityPicked,
                remainingQuantity =
                    line.QuantityToPick - line.QuantityPicked
            });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(
                ex,
                "Error confirming picking line {PickingTaskLineId} for task {PickingTaskId}",
                lineId,
                id);

            return StatusCode(500, new
            {
                message = "An error occurred while confirming the picked quantity."
            });
        }
    }

    private long? GetCurrentUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);

        return long.TryParse(value, out var userId)
            ? userId
            : null;
    }

    private static PickingTaskResponseDto MapTask(PickingTask task)
    {
        var lines = task.PickingTaskLines
            .OrderBy(l => l.PickingTaskLineId)
            .Select(l => new PickingTaskLineResponseDto
            {
                PickingTaskLineId = l.PickingTaskLineId,
                ReservationId = l.ReservationId,
                SalesOrderLineId = l.SalesOrderLineId,
                ItemId = l.Reservation.Lot.ItemId,
                ItemCode = l.Reservation.Lot.Item.ItemCode,
                ItemName = l.Reservation.Lot.Item.ItemName,
                LotId = l.Reservation.LotId,
                BatchCode = l.Reservation.Lot.BatchCode,
                BinId = l.Reservation.BinId,
                BinCode = l.Reservation.Bin.BinCode,
                QuantityToPick = l.QuantityToPick,
                QuantityPicked = l.QuantityPicked,
                Status = l.Status,
                PickedAt = l.PickedAt,
                PickedBy = l.PickedBy,
                Remarks = l.Remarks
            })
            .ToList();

        return new PickingTaskResponseDto
        {
            PickingTaskId = task.PickingTaskId,
            PickingTaskNumber = task.PickingTaskNumber,
            SalesOrderId = task.SalesOrderId,
            SalesOrderNumber = task.SalesOrder.SalesOrderNumber,
            AssignedTo = task.AssignedTo,
            Status = task.Status,
            CreatedAt = task.CreatedAt,
            StartedAt = task.StartedAt,
            CompletedAt = task.CompletedAt,
            Remarks = task.Remarks,
            TotalLines = lines.Count,
            TotalQuantityToPick = lines.Sum(l => l.QuantityToPick),
            TotalQuantityPicked = lines.Sum(l => l.QuantityPicked),
            Lines = lines
        };
    }
}
