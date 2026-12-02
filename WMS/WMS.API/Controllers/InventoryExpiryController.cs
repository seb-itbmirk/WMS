
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Controllers;

[Authorize(Policy = "Permission:inventory.view")]
[ApiController]
[Route("api/inventory-alerts")]
public class InventoryExpiryController : ControllerBase
{
    private readonly WmsDbContext _context;

    public InventoryExpiryController(WmsDbContext context)
    {
        _context = context;
    }

    private long? GetCurrentUserId()
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdClaim, out var userId))
            return null;

        return userId;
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


    // GET: api/inventory-alerts/low-stock
    [HttpGet("low-stock")]
    public async Task<IActionResult> GetLowStockAlerts()
    {
        var userId = GetCurrentUserId();

        if (userId == null)
            return Unauthorized();

        var warehouseIds =
            await GetAccessibleWarehouseIdsAsync(userId.Value);

        if (warehouseIds.Count == 0)
        {
            return Ok(new
            {
                totalItems = 0,
                alerts = new List<object>()
            });
        }

        var items = await _context.Items
            .AsNoTracking()
            .Where(i => i.IsActive && i.ReorderLevel > 0)
            .Select(i => new
            {
                i.ItemId,
                i.ItemCode,
                i.ItemName,
                i.ReorderLevel,

                QuantityOnHand = _context.InventoryBalances
                    .Where(b =>
                        b.Lot.ItemId == i.ItemId &&
                        warehouseIds.Contains(
                            b.Bin.Zone.WarehouseId) &&
                        b.StockStatus == "AVAILABLE")
                    .Sum(b => (decimal?)b.QuantityOnHand) ?? 0m,

                QuantityReserved = _context.InventoryBalances
                    .Where(b =>
                        b.Lot.ItemId == i.ItemId &&
                        warehouseIds.Contains(
                            b.Bin.Zone.WarehouseId) &&
                        b.StockStatus == "AVAILABLE")
                    .Sum(b => (decimal?)b.QuantityReserved) ?? 0m
            })
            .ToListAsync();

        var alerts = items
            .Select(i => new
            {
                i.ItemId,
                i.ItemCode,
                i.ItemName,
                i.ReorderLevel,
                i.QuantityOnHand,
                i.QuantityReserved,

                AvailableQuantity =
                    i.QuantityOnHand - i.QuantityReserved,

                ShortageQuantity = Math.Max(
                    0m,
                    i.ReorderLevel -
                    (i.QuantityOnHand - i.QuantityReserved))
            })
            .Where(i => i.AvailableQuantity <= i.ReorderLevel)
            .OrderBy(i => i.AvailableQuantity)
            .ToList();

        return Ok(new
        {
            totalItems = alerts.Count,
            alerts
        });
    }


    // GET: api/inventory-alerts/expiry
    // Example: api/inventory-alerts/expiry?daysAhead=30
    [HttpGet("expiry")]
    public async Task<IActionResult> GetExpiryAlerts(
        [FromQuery] int daysAhead = 30)
    {
        if (daysAhead < 0 || daysAhead > 365)
        {
            return BadRequest(new
            {
                message = "daysAhead must be between 0 and 365."
            });
        }

        var userId = GetCurrentUserId();

        if (userId == null)
            return Unauthorized();

        var warehouseIds =
            await GetAccessibleWarehouseIdsAsync(userId.Value);

        if (warehouseIds.Count == 0)
        {
            return Ok(new
            {
                daysAhead,
                totalExpired = 0,
                totalExpiringSoon = 0,
                alerts = new List<object>()
            });
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var alertEndDate = today.AddDays(daysAhead);

        var alerts = await _context.InventoryBalances
            .AsNoTracking()
            .Where(b =>
                warehouseIds.Contains(b.Bin.Zone.WarehouseId) &&
                b.QuantityOnHand > 0 &&
                b.Lot.ExpiryDate.HasValue &&
                b.Lot.ExpiryDate.Value <= alertEndDate)
            .OrderBy(b => b.Lot.ExpiryDate)
            .ThenBy(b => b.Lot.Item.ItemCode)
            .Select(b => new
            {
                b.BalanceId,
                b.LotId,

                b.Lot.BatchCode,
                b.Lot.SupplierBatchCode,
                b.Lot.ExpiryDate,

                b.Lot.ItemId,
                ItemCode = b.Lot.Item.ItemCode,
                ItemName = b.Lot.Item.ItemName,

                b.BinId,
                BinCode = b.Bin.BinCode,

                WarehouseId = b.Bin.Zone.WarehouseId,
                WarehouseCode =
                    b.Bin.Zone.Warehouse.WarehouseCode,
                WarehouseName =
                    b.Bin.Zone.Warehouse.WarehouseName,

                b.StockStatus,
                b.QuantityOnHand,
                b.QuantityReserved,

                AvailableQuantity =
                    b.QuantityOnHand - b.QuantityReserved
            })
            .ToListAsync();

        var result = alerts.Select(a =>
        {
            var daysRemaining =
                a.ExpiryDate!.Value.DayNumber - today.DayNumber;

            return new
            {
                a.BalanceId,
                a.LotId,
                a.BatchCode,
                a.SupplierBatchCode,
                a.ExpiryDate,

                a.ItemId,
                a.ItemCode,
                a.ItemName,

                a.BinId,
                a.BinCode,

                a.WarehouseId,
                a.WarehouseCode,
                a.WarehouseName,

                a.StockStatus,
                a.QuantityOnHand,
                a.QuantityReserved,
                a.AvailableQuantity,

                DaysRemaining = daysRemaining,

                AlertStatus = daysRemaining < 0
                    ? "EXPIRED"
                    : daysRemaining == 0
                        ? "EXPIRES_TODAY"
                        : "EXPIRING_SOON"
            };
        }).ToList();

        return Ok(new
        {
            daysAhead,

            totalExpired = result.Count(a =>
                a.AlertStatus == "EXPIRED"),

            totalExpiringSoon = result.Count(a =>
                a.AlertStatus != "EXPIRED"),

            alerts = result
        });
    }
}
