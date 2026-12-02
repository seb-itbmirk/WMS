
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Controllers;

[ApiController]
[Route("api/stock-alerts")]
[Authorize(Policy = "Permission:inventory.view")]
public class StockAlertsController : ControllerBase
{
    private readonly WmsDbContext _context;

    public StockAlertsController(WmsDbContext context)
    {
        _context = context;
    }

    // GET: api/stock-alerts?warehouseId=1&expiringWithinDays=30
    [HttpGet]
    public async Task<IActionResult> GetStockAlerts(
        [FromQuery] long? warehouseId,
        [FromQuery] int expiringWithinDays = 30,
        CancellationToken cancellationToken = default)
    {
        if (warehouseId.HasValue && warehouseId.Value <= 0)
            return BadRequest("Invalid warehouse ID.");

        if (expiringWithinDays < 1 || expiringWithinDays > 365)
            return BadRequest(
                "Expiring period must be between 1 and 365 days.");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var expiryLimit = today.AddDays(expiringWithinDays);

        // -----------------------------------------
        // 1. BASE INVENTORY LOT QUERY
        // -----------------------------------------

        var lotsQuery = _context.InventoryLots
            .AsNoTracking()
            .Where(l => l.InventoryBalances.Any(b =>
                b.QuantityOnHand > 0 &&
                (!warehouseId.HasValue ||
                 b.Bin.Zone.WarehouseId == warehouseId.Value)));

        // -----------------------------------------
        // 2. EXPIRED LOTS
        // -----------------------------------------

        var expiredLots = await lotsQuery
            .Where(l =>
                l.ExpiryDate.HasValue &&
                l.ExpiryDate.Value < today)
            .Select(l => new
            {
                l.LotId,
                l.ItemId,
                ItemCode = l.Item.ItemCode,
                ItemName = l.Item.ItemName,
                l.BatchCode,
                l.ExpiryDate,
                Quantity = l.InventoryBalances
                    .Where(b =>
                        b.QuantityOnHand > 0 &&
                        (!warehouseId.HasValue ||
                         b.Bin.Zone.WarehouseId == warehouseId.Value))
                    .Sum(b => b.QuantityOnHand),
                l.QualityStatus
            })
            .OrderBy(l => l.ExpiryDate)
            .ToListAsync(cancellationToken);

        // -----------------------------------------
        // 3. EXPIRING LOTS
        // -----------------------------------------

        var expiringLots = await lotsQuery
            .Where(l =>
                l.ExpiryDate.HasValue &&
                l.ExpiryDate.Value >= today &&
                l.ExpiryDate.Value <= expiryLimit)
            .Select(l => new
            {
                l.LotId,
                l.ItemId,
                ItemCode = l.Item.ItemCode,
                ItemName = l.Item.ItemName,
                l.BatchCode,
                l.ExpiryDate,
                DaysUntilExpiry =
                    l.ExpiryDate!.Value.DayNumber - today.DayNumber,
                Quantity = l.InventoryBalances
                    .Where(b =>
                        b.QuantityOnHand > 0 &&
                        (!warehouseId.HasValue ||
                         b.Bin.Zone.WarehouseId == warehouseId.Value))
                    .Sum(b => b.QuantityOnHand),
                l.QualityStatus
            })
            .OrderBy(l => l.ExpiryDate)
            .ToListAsync(cancellationToken);

        // -----------------------------------------
        // 4. LOW STOCK ITEMS
        // Available = On Hand - Reserved
        // -----------------------------------------

        var lowStockItems = await _context.Items
            .AsNoTracking()
            .Where(i =>
                i.IsActive &&
                i.ReorderLevel > 0)
            .Select(i => new
            {
                i.ItemId,
                i.ItemCode,
                i.ItemName,
                i.ReorderLevel,

                AvailableQuantity =
                    i.InventoryLots
                        .SelectMany(l => l.InventoryBalances)
                        .Where(b =>
                            b.StockStatus == "AVAILABLE" &&
                            (!warehouseId.HasValue ||
                             b.Bin.Zone.WarehouseId == warehouseId.Value))
                        .Sum(b => (decimal?)(
                            b.QuantityOnHand - b.QuantityReserved
                        )) ?? 0m
            })
            .Where(i =>
                i.AvailableQuantity <= i.ReorderLevel)
            .Select(i => new
            {
                i.ItemId,
                i.ItemCode,
                i.ItemName,
                i.ReorderLevel,
                i.AvailableQuantity,
                ShortageQuantity =
                    Math.Max(
                        0m,
                        i.ReorderLevel - i.AvailableQuantity)
            })
            .OrderBy(i => i.AvailableQuantity)
            .ToListAsync(cancellationToken);

        // -----------------------------------------
        // 5. QUARANTINED STOCK
        // -----------------------------------------

        var quarantinedLots = await lotsQuery
            .Where(l =>
                l.QualityStatus.ToUpper() == "QUARANTINED" ||
                l.InventoryBalances.Any(b =>
                    b.QuantityOnHand > 0 &&
                    b.StockStatus == "QUARANTINED" &&
                    (!warehouseId.HasValue ||
                     b.Bin.Zone.WarehouseId == warehouseId.Value)))
            .Select(l => new
            {
                l.LotId,
                l.ItemId,
                ItemCode = l.Item.ItemCode,
                ItemName = l.Item.ItemName,
                l.BatchCode,
                l.QualityStatus,
                Quantity = l.InventoryBalances
                    .Where(b =>
                        b.QuantityOnHand > 0 &&
                        (!warehouseId.HasValue ||
                         b.Bin.Zone.WarehouseId == warehouseId.Value))
                    .Sum(b => b.QuantityOnHand)
            })
            .ToListAsync(cancellationToken);

        // -----------------------------------------
        // 6. RETURN STOCK ALERT SUMMARY
        // -----------------------------------------

        return Ok(new
        {
            GeneratedAt = DateTime.UtcNow,
            WarehouseId = warehouseId,
            ExpiringWithinDays = expiringWithinDays,

            Summary = new
            {
                ExpiredLots = expiredLots.Count,
                ExpiringLots = expiringLots.Count,
                LowStockItems = lowStockItems.Count,
                QuarantinedLots = quarantinedLots.Count
            },

            ExpiredLots = expiredLots,
            ExpiringLots = expiringLots,
            LowStockItems = lowStockItems,
            QuarantinedLots = quarantinedLots
        });
    }
}
