
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using WMS.API.Data;
using WMS.API.DTOs.StockCounts;
using WMS.API.Models;

namespace WMS.API.Controllers
{
    [Route("api/stock-counts")]
    [ApiController]
    public class StockCountsController : ControllerBase
    {
        private readonly WmsDbContext _context;

        public StockCountsController(WmsDbContext context)
        {
            _context = context;
        }

        // Checks whether the warehouse has the requested process enabled.
        private async Task<bool> WarehouseSupportsProcessAsync(
            long warehouseId,
            string processCode)
        {
            return await _context.WarehouseProcessAssignments
                .AnyAsync(a =>
                    a.WarehouseId == warehouseId &&
                    a.Process.ProcessCode == processCode &&
                    a.Process.IsActive);
        }

        // Gets the authenticated user's ID from the JWT.
        private long? GetCurrentUserId()
        {
            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            return long.TryParse(userId, out var id)
                ? id
                : null;
        }

        // Gets all warehouses assigned to the authenticated user.
        private async Task<List<long>> GetAccessibleWarehouseIdsAsync()
        {
            var userId = GetCurrentUserId();

            if (!userId.HasValue)
                return new List<long>();

            return await _context.Database
                .SqlQuery<long>($"""
                    SELECT warehouse_id AS "Value"
                    FROM user_warehouse_access
                    WHERE user_id = {userId.Value}
                    """)
                .ToListAsync();
        }

        // Checks whether the authenticated user can access a warehouse.
        private async Task<bool> HasWarehouseAccessAsync(long warehouseId)
        {
            var userId = GetCurrentUserId();

            if (!userId.HasValue)
                return false;

            return await _context.Database
                .SqlQuery<bool>($"""
                    SELECT EXISTS (
                        SELECT 1
                        FROM user_warehouse_access
                        WHERE user_id = {userId.Value}
                          AND warehouse_id = {warehouseId}
                    ) AS "Value"
                    """)
                .SingleAsync();
        }

        // GET: api/stock-counts
        [Authorize(Policy = "Permission:inventory.view")]
        [HttpGet]
        public async Task<IActionResult> GetStockCounts()
        {
            var warehouseIds =
                await GetAccessibleWarehouseIdsAsync();

            var counts = await _context.StockCounts
                .AsNoTracking()
                .Where(sc => warehouseIds.Contains(sc.WarehouseId))
                .OrderByDescending(sc => sc.CountDate)
                .ThenByDescending(sc => sc.StockCountId)
                .Select(sc => new
                {
                    sc.StockCountId,
                    sc.CountNumber,
                    sc.WarehouseId,
                    WarehouseName = sc.Warehouse.WarehouseName,
                    sc.CountDate,
                    sc.Status,
                    sc.CreatedBy
                })
                .ToListAsync();

            return Ok(counts);
        }

        // GET: api/stock-counts/{id}
        [Authorize(Policy = "Permission:inventory.view")]
        [HttpGet("{id:long}")]
        public async Task<IActionResult> GetStockCount(long id)
        {
            if (id <= 0)
                return BadRequest("A valid stock count ID is required.");

            var warehouseIds =
                await GetAccessibleWarehouseIdsAsync();

            var count = await _context.StockCounts
                .AsNoTracking()
                .Where(sc =>
                    sc.StockCountId == id &&
                    warehouseIds.Contains(sc.WarehouseId))
                .Select(sc => new
                {
                    sc.StockCountId,
                    sc.CountNumber,
                    sc.WarehouseId,
                    WarehouseName = sc.Warehouse.WarehouseName,
                    sc.CountDate,
                    sc.Status,
                    sc.CreatedBy,
                    Lines = sc.StockCountLines
                        .OrderBy(line => line.StockCountLineId)
                        .Select(line => new
                        {
                            line.StockCountLineId,
                            line.LotId,
                            line.Lot.BatchCode,
                            line.Lot.Item.ItemCode,
                            line.Lot.Item.ItemName,
                            line.BinId,
                            line.Bin.BinCode,
                            line.SystemQuantity,
                            line.CountedQuantity,
                            line.CountedBy,
                            CountedByName = line.CountedByNavigation == null
                                ? null
                                : line.CountedByNavigation.Username,
                            line.CountedAt,
                            DifferenceQuantity = line.CountedQuantity.HasValue
                                ? line.CountedQuantity.Value - line.SystemQuantity
                                : (decimal?)null
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();

            if (count == null)
                return NotFound("Stock count not found.");

            return Ok(count);
        }

        // POST: api/stock-counts
        [Authorize(Policy = "Permission:inventory.count")]
        [HttpPost]
        public async Task<IActionResult> CreateStockCount(
            [FromBody] CreateStockCountDto dto)
        {
            if (dto == null)
                return BadRequest("Stock count details are required.");

            if (string.IsNullOrWhiteSpace(dto.CountNumber))
                return BadRequest("Count number is required.");

            string countNumber = dto.CountNumber.Trim();

            if (countNumber.Length > 50)
                return BadRequest("Count number cannot exceed 50 characters.");

            if (dto.WarehouseId <= 0)
                return BadRequest("A valid warehouse is required.");

            if (dto.CountDate == default)
                return BadRequest("A valid count date is required.");

            var currentUserId = GetCurrentUserId();

            if (!currentUserId.HasValue)
                return Unauthorized();

            if (!await HasWarehouseAccessAsync(dto.WarehouseId))
                return Forbid();

            if (!await WarehouseSupportsProcessAsync(
                    dto.WarehouseId,
                    "STOCK_COUNT"))
            {
                return BadRequest(
                    "Stock Counting is not enabled for this warehouse.");
            }

            var warehouseExists = await _context.Warehouses
                .AsNoTracking()
                .AnyAsync(w =>
                    w.WarehouseId == dto.WarehouseId &&
                    w.IsActive);

            if (!warehouseExists)
                return BadRequest("Active warehouse not found.");

            var numberExists = await _context.StockCounts
                .AnyAsync(sc => sc.CountNumber == countNumber);

            if (numberExists)
                return Conflict("Count number already exists.");

            var count = new StockCount
            {
                CountNumber = countNumber,
                WarehouseId = dto.WarehouseId,
                CountDate = DateTime.SpecifyKind(
                    dto.CountDate,
                    DateTimeKind.Utc),
                Status = "OPEN",
                CreatedBy = currentUserId.Value
            };

            try
            {
                _context.StockCounts.Add(count);
                await _context.SaveChangesAsync();

                return CreatedAtAction(
                    nameof(GetStockCount),
                    new { id = count.StockCountId },
                    new
                    {
                        count.StockCountId,
                        count.CountNumber,
                        count.WarehouseId,
                        count.CountDate,
                        count.Status
                    });
            }
            catch (DbUpdateException)
            {
                return Conflict(
                    "Unable to create stock count. Check whether the count number already exists.");
            }
        }

        // POST: api/stock-counts/{id}/lines
        [Authorize(Policy = "Permission:inventory.count")]
        [HttpPost("{id:long}/lines")]
        public async Task<IActionResult> AddStockCountLine(
            long id,
            [FromBody] AddStockCountLineDto dto)
        {
            if (id <= 0)
                return BadRequest("A valid stock count ID is required.");

            if (dto == null)
                return BadRequest("Stock count line details are required.");

            if (dto.LotId <= 0 || dto.BinId <= 0)
                return BadRequest("Valid lot and bin are required.");

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var count = await LockStockCountAsync(id);

                if (count == null)
                    return NotFound("Stock count not found.");

                if (!await HasWarehouseAccessAsync(count.WarehouseId))
                    return NotFound("Stock count not found.");

                if (!await WarehouseSupportsProcessAsync(
                        count.WarehouseId,
                        "STOCK_COUNT"))
                {
                    return BadRequest(
                        "Stock Counting is not enabled for this warehouse.");
                }

                if (count.Status != "OPEN" &&
                    count.Status != "IN_PROGRESS")
                {
                    return BadRequest(
                        "Lines can only be added to OPEN or IN_PROGRESS stock counts.");
                }

                var bin = await _context.StorageBins
                    .Include(b => b.Zone)
                    .FirstOrDefaultAsync(b =>
                        b.BinId == dto.BinId &&
                        b.IsActive &&
                        b.Zone.WarehouseId == count.WarehouseId);

                if (bin == null)
                {
                    return BadRequest(
                        "Active bin does not belong to the selected warehouse.");
                }

                var lot = await _context.InventoryLots
                    .Include(l => l.Item)
                    .FirstOrDefaultAsync(l => l.LotId == dto.LotId);

                if (lot == null)
                    return BadRequest("Inventory lot not found.");

                var duplicate = await _context.StockCountLines
                    .AnyAsync(line =>
                        line.StockCountId == id &&
                        line.LotId == dto.LotId &&
                        line.BinId == dto.BinId);

                if (duplicate)
                {
                    return Conflict(
                        "This lot and bin already exist in the stock count.");
                }

                var balance = await _context.InventoryBalances
                    .AsNoTracking()
                    .FirstOrDefaultAsync(b =>
                        b.LotId == dto.LotId &&
                        b.BinId == dto.BinId &&
                        b.StockStatus == "AVAILABLE");

                decimal systemQuantity =
                    balance?.QuantityOnHand ?? 0;

                var line = new StockCountLine
                {
                    StockCountId = id,
                    LotId = dto.LotId,
                    BinId = dto.BinId,
                    SystemQuantity = systemQuantity
                };

                _context.StockCountLines.Add(line);

                if (count.Status == "OPEN")
                    count.Status = "IN_PROGRESS";

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    line.StockCountLineId,
                    line.StockCountId,
                    line.LotId,
                    lot.BatchCode,
                    lot.Item.ItemCode,
                    lot.Item.ItemName,
                    line.BinId,
                    bin.BinCode,
                    line.SystemQuantity,
                    line.CountedQuantity,
                    count.Status
                });
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();

                return Conflict(
                    "Unable to add stock count line. Check for duplicate lot and bin entries.");
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // PUT: api/stock-counts/{id}/lines/{lineId}
        [Authorize(Policy = "Permission:inventory.count")]
        [HttpPut("{id:long}/lines/{lineId:long}")]
        public async Task<IActionResult> RecordStockCount(
            long id,
            long lineId,
            [FromBody] RecordStockCountDto dto)
        {
            if (id <= 0 || lineId <= 0)
                return BadRequest("Valid stock count and line IDs are required.");

            if (dto == null)
                return BadRequest("Physical count details are required.");

            if (dto.CountedQuantity < 0)
                return BadRequest("Counted quantity cannot be negative.");

            var currentUserId = GetCurrentUserId();

            if (!currentUserId.HasValue)
                return Unauthorized();

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var count = await LockStockCountAsync(id);

                if (count == null)
                    return NotFound("Stock count not found.");

                if (!await HasWarehouseAccessAsync(count.WarehouseId))
                    return NotFound("Stock count not found.");

                if (!await WarehouseSupportsProcessAsync(
                        count.WarehouseId,
                        "STOCK_COUNT"))
                {
                    return BadRequest(
                        "Stock Counting is not enabled for this warehouse.");
                }

                if (count.Status != "OPEN" &&
                    count.Status != "IN_PROGRESS")
                {
                    return BadRequest(
                        "Physical counts can only be recorded for OPEN or IN_PROGRESS stock counts.");
                }

                var line = await _context.StockCountLines
                    .FirstOrDefaultAsync(line =>
                        line.StockCountLineId == lineId &&
                        line.StockCountId == id);

                if (line == null)
                    return NotFound("Stock count line not found.");

                line.CountedQuantity = dto.CountedQuantity;
                line.CountedBy = currentUserId.Value;
                line.CountedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    line.StockCountLineId,
                    line.StockCountId,
                    line.LotId,
                    line.BinId,
                    line.SystemQuantity,
                    line.CountedQuantity,
                    line.CountedBy,
                    line.CountedAt,
                    DifferenceQuantity =
                        line.CountedQuantity.Value - line.SystemQuantity
                });
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();

                return BadRequest(
                    "Database error while recording stock count.");
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // POST: api/stock-counts/{id}/complete
        [Authorize(Policy = "Permission:inventory.count")]
        [HttpPost("{id:long}/complete")]
        public async Task<IActionResult> CompleteStockCount(long id)
        {
            if (id <= 0)
                return BadRequest("A valid stock count ID is required.");

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var count = await LockStockCountAsync(id);

                if (count == null)
                    return NotFound("Stock count not found.");

                if (!await HasWarehouseAccessAsync(count.WarehouseId))
                    return NotFound("Stock count not found.");

                if (!await WarehouseSupportsProcessAsync(
                        count.WarehouseId,
                        "STOCK_COUNT"))
                {
                    return BadRequest(
                        "Stock Counting is not enabled for this warehouse.");
                }

                if (count.Status != "IN_PROGRESS")
                {
                    return BadRequest(
                        "Only IN_PROGRESS stock counts can be completed.");
                }

                var lines = await _context.StockCountLines
                    .Where(line => line.StockCountId == id)
                    .ToListAsync();

                if (!lines.Any())
                {
                    return BadRequest(
                        "Cannot complete a stock count without lines.");
                }

                var uncountedLines = lines
                    .Where(line => line.CountedQuantity == null)
                    .Select(line => line.StockCountLineId)
                    .ToList();

                if (uncountedLines.Any())
                {
                    return BadRequest(new
                    {
                        Message = "All stock count lines must have a physical count before completion.",
                        UncountedLines = uncountedLines
                    });
                }

                count.Status = "COMPLETED";

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    Message = "Stock count completed successfully.",
                    count.StockCountId,
                    count.CountNumber,
                    count.Status,
                    TotalLines = lines.Count
                });
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();

                return BadRequest(
                    "Database error while completing stock count.");
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // POST: api/stock-counts/{id}/post
        [Authorize(Policy = "Permission:inventory.adjust")]
        [HttpPost("{id:long}/post")]
        public async Task<IActionResult> PostStockCount(
            long id,
            [FromBody] PostStockCountDto dto)
        {
            if (id <= 0)
                return BadRequest("A valid stock count ID is required.");

            if (dto == null)
                return BadRequest("Posting details are required.");

            var currentUserId = GetCurrentUserId();

            if (!currentUserId.HasValue)
                return Unauthorized();

            await using var dbTransaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var count = await LockStockCountAsync(id);

                if (count == null)
                    return NotFound("Stock count not found.");

                if (!await HasWarehouseAccessAsync(count.WarehouseId))
                    return NotFound("Stock count not found.");

                if (!await WarehouseSupportsProcessAsync(
                        count.WarehouseId,
                        "STOCK_COUNT"))
                {
                    return BadRequest(
                        "Stock Counting is not enabled for this warehouse.");
                }

                if (count.Status != "COMPLETED")
                {
                    return BadRequest(
                        "Only COMPLETED stock counts can be posted.");
                }

                var lines = await _context.StockCountLines
                    .Where(line => line.StockCountId == id)
                    .Include(line => line.Lot)
                        .ThenInclude(lot => lot.Item)
                    .OrderBy(line => line.StockCountLineId)
                    .ToListAsync();

                if (!lines.Any())
                    return BadRequest("Stock count has no lines.");

                if (lines.Any(line => line.CountedQuantity == null))
                {
                    return BadRequest(
                        "All stock count lines must have a physical count.");
                }

                var inventoryTransactionLines =
                    new List<InventoryTransactionLine>();

                foreach (var line in lines)
                {
                    var balance = await _context.InventoryBalances
                        .FromSqlInterpolated($@"
                            SELECT *
                            FROM inventory_balances
                            WHERE lot_id = {line.LotId}
                              AND bin_id = {line.BinId}
                              AND stock_status = 'AVAILABLE'
                            FOR UPDATE")
                        .FirstOrDefaultAsync();

                    decimal currentQuantity =
                        balance?.QuantityOnHand ?? 0;

                    if (currentQuantity != line.SystemQuantity)
                    {
                        return Conflict(new
                        {
                            Message = "Inventory changed after the stock count was created. Please review the stock count before posting.",
                            line.StockCountLineId,
                            line.LotId,
                            line.BinId,
                            OriginalSystemQuantity = line.SystemQuantity,
                            CurrentSystemQuantity = currentQuantity
                        });
                    }

                    decimal difference =
                        line.CountedQuantity!.Value - currentQuantity;

                    if (difference == 0)
                        continue;

                    if (difference < 0)
                    {
                        if (balance == null ||
                            balance.QuantityOnHand + difference <
                            balance.QuantityReserved)
                        {
                            return BadRequest(new
                            {
                                Message = "Adjustment would reduce inventory below its reserved quantity.",
                                line.StockCountLineId,
                                line.LotId,
                                line.BinId
                            });
                        }

                        balance.QuantityOnHand += difference;
                        balance.UpdatedAt = DateTime.UtcNow;
                    }
                    else
                    {
                        if (balance == null)
                        {
                            balance = new InventoryBalance
                            {
                                LotId = line.LotId,
                                BinId = line.BinId,
                                StockStatus = "AVAILABLE",
                                QuantityOnHand = difference,
                                QuantityReserved = 0,
                                UpdatedAt = DateTime.UtcNow
                            };

                            _context.InventoryBalances.Add(balance);
                        }
                        else
                        {
                            balance.QuantityOnHand += difference;
                            balance.UpdatedAt = DateTime.UtcNow;
                        }
                    }

                    inventoryTransactionLines.Add(
                        new InventoryTransactionLine
                        {
                            LotId = line.LotId,
                            FromBinId = difference < 0
                                ? line.BinId
                                : null,
                            ToBinId = difference > 0
                                ? line.BinId
                                : null,
                            Quantity = Math.Abs(difference),
                            UomId = line.Lot.Item.BaseUomId,
                            LineRemarks =
                                $"Stock count variance: {count.CountNumber}"
                        });
                }

                var now = DateTime.UtcNow;

                var inventoryTransaction = new InventoryTransaction
                {
                    TransactionNumber = $"SC-{Guid.NewGuid():N}",
                    TransactionType = "COUNT_VARIANCE",
                    TransactionDate = now,
                    ReferenceNumber = count.CountNumber,
                    Remarks = $"Posted stock count: {count.CountNumber}",
                    Status = "POSTED",
                    CreatedBy = count.CreatedBy,
                    PostedBy = currentUserId.Value,
                    PostedAt = now,
                    InventoryTransactionLines =
                        inventoryTransactionLines
                };

                _context.InventoryTransactions.Add(inventoryTransaction);

                count.Status = "POSTED";

                await _context.SaveChangesAsync();
                await dbTransaction.CommitAsync();

                return Ok(new
                {
                    Message = "Stock count posted successfully.",
                    count.StockCountId,
                    count.CountNumber,
                    count.Status,
                    InventoryTransactionNumber =
                        inventoryTransaction.TransactionNumber,
                    TotalLines = lines.Count,
                    AdjustedLines = inventoryTransactionLines.Count
                });
            }
            catch (DbUpdateException)
            {
                await dbTransaction.RollbackAsync();

                return BadRequest(
                    "Database error while posting stock count.");
            }
            catch
            {
                await dbTransaction.RollbackAsync();
                throw;
            }
        }

        // Locks a stock count row to prevent concurrent modifications.
        private async Task<StockCount?> LockStockCountAsync(long id)
        {
            return await _context.StockCounts
                .FromSqlInterpolated($@"
                    SELECT *
                    FROM stock_counts
                    WHERE stock_count_id = {id}
                    FOR UPDATE")
                .FirstOrDefaultAsync();
        }
    }
}
