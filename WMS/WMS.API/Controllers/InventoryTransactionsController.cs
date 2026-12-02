using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using WMS.API.Data;

namespace WMS.API.Controllers;

[Authorize(Policy = "Permission:inventory.view")]
[Route("api/inventory-transactions")]
[ApiController]
public class InventoryTransactionsController : ControllerBase
{
    private readonly WmsDbContext _context;

    public InventoryTransactionsController(WmsDbContext context)
    {
        _context = context;
    }

    private long? GetCurrentUserId()
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        return long.TryParse(userIdClaim, out var userId)
            ? userId
            : null;
    }

    private async Task<List<long>> GetAccessibleWarehouseIdsAsync(
        long userId)
    {
        return await _context.Database
            .SqlQuery<long>($"""
                SELECT warehouse_id AS "Value"
                FROM user_warehouse_access
                WHERE user_id = {userId}
                """)
            .ToListAsync();
    }

    // GET: api/inventory-transactions
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? transactionNumber,
        [FromQuery] string? transactionType,
        [FromQuery] string? referenceNumber,
        [FromQuery] string? status,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var userId = GetCurrentUserId();

        if (userId == null)
            return Unauthorized();

        if (fromDate.HasValue &&
            toDate.HasValue &&
            fromDate.Value > toDate.Value)
        {
            return BadRequest(new
            {
                message = "From date cannot be later than to date."
            });
        }

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var warehouseIds =
            await GetAccessibleWarehouseIdsAsync(userId.Value);

        if (warehouseIds.Count == 0)
        {
            return Ok(new
            {
                data = new List<object>(),
                pagination = new
                {
                    page,
                    pageSize,
                    totalRecords = 0,
                    totalPages = 0
                }
            });
        }

        // A line is visible only when all its non-null
        // source and destination bins belong to accessible warehouses.
        var accessibleLines = _context.InventoryTransactionLines
            .AsNoTracking()
            .Where(line =>
                (!line.FromBinId.HasValue ||
                 warehouseIds.Contains(
                     line.FromBin!.Zone.WarehouseId))
                &&
                (!line.ToBinId.HasValue ||
                 warehouseIds.Contains(
                     line.ToBin!.Zone.WarehouseId))
                &&
                (line.FromBinId.HasValue ||
                 line.ToBinId.HasValue));

        var query = _context.InventoryTransactions
            .AsNoTracking()
            .Where(transaction =>
                accessibleLines.Any(line =>
                    line.TransactionId == transaction.TransactionId));

        if (!string.IsNullOrWhiteSpace(transactionNumber))
        {
            var search = transactionNumber.Trim();

            query = query.Where(t =>
                t.TransactionNumber.Contains(search));
        }

        if (!string.IsNullOrWhiteSpace(transactionType))
        {
            var type = transactionType.Trim().ToUpperInvariant();

            query = query.Where(t =>
                t.TransactionType == type);
        }

        if (!string.IsNullOrWhiteSpace(referenceNumber))
        {
            var reference = referenceNumber.Trim();

            query = query.Where(t =>
                t.ReferenceNumber != null &&
                t.ReferenceNumber.Contains(reference));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var transactionStatus = status.Trim().ToUpperInvariant();

            query = query.Where(t =>
                t.Status == transactionStatus);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(t =>
                t.TransactionDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(t =>
                t.TransactionDate <= toDate.Value);
        }

        var totalRecords = await query.CountAsync();

        var transactions = await query
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.TransactionId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new
            {
                t.TransactionId,
                t.TransactionNumber,
                t.TransactionType,
                t.TransactionDate,
                t.ReferenceNumber,
                t.Remarks,
                t.Status,
                t.CreatedBy,
                CreatedByName = t.CreatedByNavigation != null
                    ? t.CreatedByNavigation.FullName
                    : null,
                t.PostedBy,
                PostedByName = t.PostedByNavigation != null
                    ? t.PostedByNavigation.FullName
                    : null,
                t.PostedAt,

                LineCount = accessibleLines.Count(line =>
                    line.TransactionId == t.TransactionId),

                TotalQuantity = accessibleLines
                    .Where(line =>
                        line.TransactionId == t.TransactionId)
                    .Sum(line => (decimal?)line.Quantity) ?? 0
            })
            .ToListAsync();

        return Ok(new
        {
            data = transactions,
            pagination = new
            {
                page,
                pageSize,
                totalRecords,
                totalPages = (int)Math.Ceiling(
                    totalRecords / (double)pageSize)
            }
        });
    }

    // GET: api/inventory-transactions/1
    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetById(long id)
    {
        var userId = GetCurrentUserId();

        if (userId == null)
            return Unauthorized();

        var warehouseIds =
            await GetAccessibleWarehouseIdsAsync(userId.Value);

        if (warehouseIds.Count == 0)
            return NotFound(new
            {
                message = "Inventory transaction not found."
            });

        var accessibleLines = _context.InventoryTransactionLines
            .AsNoTracking()
            .Where(line =>
                (!line.FromBinId.HasValue ||
                 warehouseIds.Contains(
                     line.FromBin!.Zone.WarehouseId))
                &&
                (!line.ToBinId.HasValue ||
                 warehouseIds.Contains(
                     line.ToBin!.Zone.WarehouseId))
                &&
                (line.FromBinId.HasValue ||
                 line.ToBinId.HasValue));

        var transaction = await _context.InventoryTransactions
            .AsNoTracking()
            .Where(t =>
                t.TransactionId == id &&
                accessibleLines.Any(line =>
                    line.TransactionId == t.TransactionId))
            .Select(t => new
            {
                t.TransactionId,
                t.TransactionNumber,
                t.TransactionType,
                t.TransactionDate,
                t.ReferenceNumber,
                t.Remarks,
                t.Status,

                t.CreatedBy,
                CreatedByName = t.CreatedByNavigation != null
                    ? t.CreatedByNavigation.FullName
                    : null,

                t.PostedBy,
                PostedByName = t.PostedByNavigation != null
                    ? t.PostedByNavigation.FullName
                    : null,

                t.PostedAt,

                Lines = accessibleLines
                    .Where(line =>
                        line.TransactionId == t.TransactionId)
                    .Select(line => new
                    {
                        line.TransactionLineId,

                        line.LotId,
                        line.Lot.BatchCode,
                        line.Lot.SupplierBatchCode,
                        line.Lot.ManufactureDate,
                        line.Lot.ExpiryDate,

                        line.Lot.ItemId,
                        ItemCode = line.Lot.Item.ItemCode,
                        ItemName = line.Lot.Item.ItemName,

                        line.FromBinId,
                        FromBinCode = line.FromBin != null
                            ? line.FromBin.BinCode
                            : null,

                        FromWarehouse = line.FromBin != null
                            ? line.FromBin.Zone.Warehouse.WarehouseName
                            : null,

                        line.ToBinId,
                        ToBinCode = line.ToBin != null
                            ? line.ToBin.BinCode
                            : null,

                        ToWarehouse = line.ToBin != null
                            ? line.ToBin.Zone.Warehouse.WarehouseName
                            : null,

                        line.Quantity,
                        line.UomId,
                        UomCode = line.Uom.UomCode,

                        line.StockStatus,
                        line.LineRemarks
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync();

        if (transaction == null)
        {
            return NotFound(new
            {
                message = "Inventory transaction not found."
            });
        }

        return Ok(transaction);
    }
}
