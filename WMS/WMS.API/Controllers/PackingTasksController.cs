
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.DTOs.PackingTasks;
using WMS.API.Models;

namespace WMS.API.Controllers
{
    [ApiController]
    [Route("api/packing-tasks")]
    public class PackingTasksController : ControllerBase
    {
        private readonly WmsDbContext _context;
        private readonly ILogger<PackingTasksController> _logger;

        public PackingTasksController(
            WmsDbContext context,
            ILogger<PackingTasksController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // GET: api/packing-tasks
        [Authorize(Policy = "Permission:outbound.view")]
        [HttpGet]
        public async Task<IActionResult> GetPackingTasks(
            [FromQuery] string? status = null)
        {
            var query = GetPackingTaskQuery();

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(x =>
                    x.Status.ToUpper() == status.Trim().ToUpper());
            }

            var tasks = await query
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync();

            return Ok(tasks.Select(MapPackingTask));
        }

        // GET: api/packing-tasks/5
        [Authorize(Policy = "Permission:outbound.view")]
        [HttpGet("{id:long}")]
        public async Task<IActionResult> GetPackingTask(long id)
        {
            var task = await GetPackingTaskQuery()
                .FirstOrDefaultAsync(p => p.PackingTaskId == id);

            if (task == null)
            {
                return NotFound(new
                {
                    message = "Packing task not found."
                });
            }

            return Ok(MapPackingTask(task));
        }

        // POST: api/packing-tasks/picking-tasks/5
        [Authorize(Policy = "Permission:outbound.pack")]
        [HttpPost("picking-tasks/{pickingTaskId:long}")]
        public async Task<IActionResult> CreatePackingTask(
            long pickingTaskId,
            [FromBody] CreatePackingTaskDto dto)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.Serializable);

            try
            {
                var pickingTask = await _context.PickingTasks
                    .Include(p => p.SalesOrder)
                    .Include(p => p.PickingTaskLines)
                    .FirstOrDefaultAsync(p =>
                        p.PickingTaskId == pickingTaskId);

                if (pickingTask == null)
                {
                    return NotFound(new
                    {
                        message = "Picking task not found."
                    });
                }

                if (!await WarehouseSupportsProcessAsync(
                        pickingTask.SalesOrder.WarehouseId, "PACKING"))
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Packing is not enabled for the picking task's warehouse."
                    });
                }

                if (pickingTask.Status != "COMPLETED")
                {
                    return BadRequest(new
                    {
                        message = "The picking task must be completed before packing."
                    });
                }

                var existingTask = await _context.PackingTasks
                    .AnyAsync(p => p.PickingTaskId == pickingTaskId);

                if (existingTask)
                {
                    return Conflict(new
                    {
                        message = "A packing task already exists for this picking task."
                    });
                }

                if (pickingTask.PickingTaskLines.Count == 0)
                {
                    return BadRequest(new
                    {
                        message = "The picking task has no lines to pack."
                    });
                }

                if (dto.Lines == null || dto.Lines.Count == 0)
                {
                    return BadRequest(new
                    {
                        message = "At least one package line is required."
                    });
                }

                if (dto.PackedBy.HasValue)
                {
                    var userExists = await _context.AppUsers
                        .AnyAsync(u =>
                            u.UserId == dto.PackedBy.Value &&
                            u.IsActive);

                    if (!userExists)
                    {
                        return BadRequest(new
                        {
                            message = "The assigned packing user does not exist or is inactive."
                        });
                    }
                }

                var incompletePickingLines = pickingTask.PickingTaskLines
                    .Where(l =>
                        l.Status != "PICKED" ||
                        l.QuantityPicked < l.QuantityToPick)
                    .ToList();

                if (incompletePickingLines.Any())
                {
                    return BadRequest(new
                    {
                        message = "All picking lines must be fully picked before creating a packing task."
                    });
                }

                var pickingLinesById = pickingTask.PickingTaskLines
                    .ToDictionary(l => l.PickingTaskLineId);

                var invalidLineIds = dto.Lines
                    .Where(l =>
                        !pickingLinesById.ContainsKey(l.PickingTaskLineId))
                    .Select(l => l.PickingTaskLineId)
                    .Distinct()
                    .ToList();

                if (invalidLineIds.Any())
                {
                    return BadRequest(new
                    {
                        message = "One or more picking task lines do not belong to this picking task.",
                        invalidPickingTaskLineIds = invalidLineIds
                    });
                }

                var requestedQuantities = dto.Lines
                    .GroupBy(l => l.PickingTaskLineId)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Sum(x => x.QuantityToPack));

                foreach (var pickingLine in pickingTask.PickingTaskLines)
                {
                    if (!requestedQuantities.TryGetValue(
                            pickingLine.PickingTaskLineId,
                            out var requestedQuantity))
                    {
                        return BadRequest(new
                        {
                            message = $"Picking line {pickingLine.PickingTaskLineId} has not been assigned to a package."
                        });
                    }

                    if (requestedQuantity != pickingLine.QuantityPicked)
                    {
                        return BadRequest(new
                        {
                            message = $"The total packing quantity for picking line {pickingLine.PickingTaskLineId} must equal its picked quantity.",
                            quantityPicked = pickingLine.QuantityPicked,
                            quantityAssignedToPackages = requestedQuantity
                        });
                    }
                }

                var packingTask = new PackingTask
                {
                    PickingTaskId = pickingTaskId,
                    Status = "PENDING",
                    CreatedAt = DateTime.UtcNow,
                    PackedBy = dto.PackedBy,
                    Remarks = dto.Remarks?.Trim()
                };

                _context.PackingTasks.Add(packingTask);

                await _context.SaveChangesAsync();

                packingTask.PackingTaskNumber =
                    $"PACK-{DateTime.UtcNow:yyyyMMdd}-{packingTask.PackingTaskId:D6}";

                foreach (var lineDto in dto.Lines)
                {
                    var packingLine = new PackingTaskLine
                    {
                        PackingTaskId = packingTask.PackingTaskId,
                        PickingTaskLineId = lineDto.PickingTaskLineId,
                        PackageNumber = lineDto.PackageNumber.Trim(),
                        QuantityToPack = lineDto.QuantityToPack,
                        QuantityPacked = 0,
                        Status = "PENDING",
                        Remarks = lineDto.Remarks?.Trim()
                    };

                    _context.PackingTaskLines.Add(packingLine);
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                var createdTask = await GetPackingTaskQuery()
                    .FirstOrDefaultAsync(p =>
                        p.PackingTaskId == packingTask.PackingTaskId);

                return CreatedAtAction(
                    nameof(GetPackingTask),
                    new { id = packingTask.PackingTaskId },
                    MapPackingTask(createdTask!));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                _logger.LogError(
                    ex,
                    "Error creating packing task for picking task {PickingTaskId}",
                    pickingTaskId);

                return StatusCode(500, new
                {
                    message = "An error occurred while creating the packing task."
                });
            }
        }

        // PUT: api/packing-tasks/5/start
        [Authorize(Policy = "Permission:outbound.pack")]
        [HttpPut("{id:long}/start")]
        public async Task<IActionResult> StartPacking(long id)
        {
            var task = await _context.PackingTasks
                .Include(p => p.PickingTask)
                    .ThenInclude(p => p.SalesOrder)
                .FirstOrDefaultAsync(p => p.PackingTaskId == id);

            if (task == null)
            {
                return NotFound(new
                {
                    message = "Packing task not found."
                });
            }

            if (!await WarehouseSupportsProcessAsync(
                    task.PickingTask.SalesOrder.WarehouseId, "PACKING"))
            {
                return BadRequest(new
                {
                    message = "Packing is not enabled for the picking task's warehouse."
                });
            }

            if (task.Status != "PENDING")
            {
                return BadRequest(new
                {
                    message = "Only pending packing tasks can be started."
                });
            }

            task.Status = "IN_PROGRESS";
            task.StartedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Packing task started successfully.",
                task.PackingTaskId,
                task.PackingTaskNumber,
                Status = task.Status,
                task.StartedAt
            });
        }

        // PUT: api/packing-tasks/5/lines/10/confirm
        [Authorize(Policy = "Permission:outbound.pack")]
        [HttpPut("{id:long}/lines/{lineId:long}/confirm")]
        public async Task<IActionResult> ConfirmPacking(
            long id,
            long lineId,
            [FromBody] ConfirmPackingDto dto)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var task = await _context.PackingTasks
                    .Include(p => p.PickingTask)
                        .ThenInclude(p => p.SalesOrder)
                    .Include(p => p.PackingTaskLines)
                    .FirstOrDefaultAsync(p => p.PackingTaskId == id);

                if (task == null)
                {
                    return NotFound(new
                    {
                        message = "Packing task not found."
                    });
                }

                if (!await WarehouseSupportsProcessAsync(
                        task.PickingTask.SalesOrder.WarehouseId, "PACKING"))
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Packing is not enabled for the picking task's warehouse."
                    });
                }

                if (task.Status != "IN_PROGRESS")
                {
                    return BadRequest(new
                    {
                        message = "The packing task must be in progress before confirming package quantities."
                    });
                }

                var line = task.PackingTaskLines
                    .FirstOrDefault(l => l.PackingTaskLineId == lineId);

                if (line == null)
                {
                    return NotFound(new
                    {
                        message = "Packing task line not found."
                    });
                }

                if (line.Status == "PACKED")
                {
                    return BadRequest(new
                    {
                        message = "This package line has already been fully packed."
                    });
                }

                if (dto.QuantityPacked <= 0)
                {
                    return BadRequest(new
                    {
                        message = "Packed quantity must be greater than zero."
                    });
                }

                var newPackedQuantity =
                    line.QuantityPacked + dto.QuantityPacked;

                if (newPackedQuantity > line.QuantityToPack)
                {
                    return BadRequest(new
                    {
                        message = "Packed quantity cannot exceed the quantity assigned to this package.",
                        quantityToPack = line.QuantityToPack,
                        quantityAlreadyPacked = line.QuantityPacked,
                        quantityRemaining =
                            line.QuantityToPack - line.QuantityPacked
                    });
                }

                line.QuantityPacked = newPackedQuantity;
                line.PackedAt = DateTime.UtcNow;
                line.PackedBy = task.PackedBy;
                line.Remarks = dto.Remarks?.Trim() ?? line.Remarks;

                line.Status =
                    line.QuantityPacked == line.QuantityToPack
                        ? "PACKED"
                        : "PENDING";

                var allLinesPacked = task.PackingTaskLines
                    .All(l =>
                        l.PackingTaskLineId == lineId
                            ? line.QuantityPacked == line.QuantityToPack
                            : l.QuantityPacked == l.QuantityToPack);

                if (allLinesPacked)
                {
                    task.Status = "COMPLETED";
                    task.CompletedAt = DateTime.UtcNow;

                    task.PickingTask.SalesOrder.Status = "PACKED";
                    task.PickingTask.SalesOrder.UpdatedAt = DateTime.UtcNow;
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    message = allLinesPacked
                        ? "All packages have been packed. Packing task completed."
                        : "Package quantity confirmed successfully.",

                    task.PackingTaskId,
                    task.PackingTaskNumber,
                    TaskStatus = task.Status,

                    line.PackingTaskLineId,
                    line.PackageNumber,
                    line.QuantityToPack,
                    line.QuantityPacked,

                    RemainingQuantity =
                        line.QuantityToPack - line.QuantityPacked,

                    LineStatus = line.Status,

                    task.CompletedAt
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                _logger.LogError(
                    ex,
                    "Error confirming packing line {PackingTaskLineId}",
                    lineId);

                return StatusCode(500, new
                {
                    message = "An error occurred while confirming the packed quantity."
                });
            }
        }

        private Task<bool> WarehouseSupportsProcessAsync(long warehouseId, string processCode)
        {
            return _context.WarehouseProcessAssignments
                .AnyAsync(a =>
                    a.WarehouseId == warehouseId &&
                    a.Process.ProcessCode == processCode &&
                    a.Process.IsActive);
        }

        private IQueryable<PackingTask> GetPackingTaskQuery()
        {
            return _context.PackingTasks
                .AsNoTracking()
                .Include(p => p.PickingTask)
                    .ThenInclude(p => p.SalesOrder)
                .Include(p => p.PackedByNavigation)
                .Include(p => p.PackingTaskLines)
                    .ThenInclude(l => l.PickingTaskLine)
                        .ThenInclude(l => l.Reservation)
                            .ThenInclude(r => r.Lot)
                                .ThenInclude(l => l.Item)
                .Include(p => p.PackingTaskLines)
                    .ThenInclude(l => l.PickingTaskLine)
                        .ThenInclude(l => l.Reservation)
                            .ThenInclude(r => r.Bin);
        }

        private static PackingTaskResponseDto MapPackingTask(
            PackingTask task)
        {
            var lines = task.PackingTaskLines
                .Select(line =>
                {
                    var pickingLine = line.PickingTaskLine;
                    var reservation = pickingLine.Reservation;
                    var lot = reservation.Lot;
                    var item = lot.Item;
                    var bin = reservation.Bin;

                    return new PackingTaskLineResponseDto
                    {
                        PackingTaskLineId = line.PackingTaskLineId,
                        PickingTaskLineId = line.PickingTaskLineId,

                        ItemId = item.ItemId,
                        ItemCode = item.ItemCode,
                        ItemName = item.ItemName,

                        LotId = lot.LotId,
                        BatchCode = lot.BatchCode,

                        BinId = bin.BinId,
                        BinCode = bin.BinCode,

                        PackageNumber = line.PackageNumber,

                        QuantityToPack = line.QuantityToPack,
                        QuantityPacked = line.QuantityPacked,
                        RemainingQuantity =
                            line.QuantityToPack - line.QuantityPacked,

                        Status = line.Status,
                        PackedAt = line.PackedAt,
                        PackedBy = line.PackedBy,
                        Remarks = line.Remarks
                    };
                })
                .OrderBy(l => l.PackageNumber)
                .ThenBy(l => l.PackingTaskLineId)
                .ToList();

            return new PackingTaskResponseDto
            {
                PackingTaskId = task.PackingTaskId,
                PackingTaskNumber = task.PackingTaskNumber,

                PickingTaskId = task.PickingTaskId,
                PickingTaskNumber = task.PickingTask.PickingTaskNumber,

                SalesOrderId = task.PickingTask.SalesOrder.SalesOrderId,
                SalesOrderNumber =
                    task.PickingTask.SalesOrder.SalesOrderNumber,

                Status = task.Status,

                CreatedAt = task.CreatedAt,
                StartedAt = task.StartedAt,
                CompletedAt = task.CompletedAt,

                PackedBy = task.PackedBy,
                PackedByName = task.PackedByNavigation?.FullName,

                Remarks = task.Remarks,

                TotalPackageLines = lines.Count,
                CompletedPackageLines =
                    lines.Count(l => l.Status == "PACKED"),

                TotalQuantityToPack =
                    lines.Sum(l => l.QuantityToPack),

                TotalQuantityPacked =
                    lines.Sum(l => l.QuantityPacked),

                RemainingQuantity =
                    lines.Sum(l => l.RemainingQuantity),

                Lines = lines
            };
        }
    }
}
