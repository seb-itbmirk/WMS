
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize(Policy = "Permission:dashboard.view")]
public class DashboardSummaryController : ControllerBase
{
    private readonly WmsDbContext _context;

    public DashboardSummaryController(WmsDbContext context)
    {
        _context = context;
    }

    // GET: api/dashboard/summary
    // GET: api/dashboard/summary?warehouseId=1
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] long? warehouseId = null)
    {
        var userIdValue = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdValue, out var userId))
            return Unauthorized();

        var currentUser = await _context.AppUsers
            .AsNoTracking()
            .Where(u => u.UserId == userId && u.IsActive)
            .Select(u => new
            {
                u.UserId,
                IsSuperAdmin = u.Roles.Any(r =>
                    r.RoleName == "Super Admin"),
                WarehouseIds = u.Warehouses
                    .Where(w => w.IsActive)
                    .Select(w => w.WarehouseId)
                    .ToList()
            })
            .FirstOrDefaultAsync();

        if (currentUser == null)
            return Unauthorized();

        if (warehouseId.HasValue &&
            !currentUser.IsSuperAdmin &&
            !currentUser.WarehouseIds.Contains(warehouseId.Value))
        {
            return Forbid();
        }

        var warehouseQuery = _context.Warehouses
            .AsNoTracking()
            .Where(w => w.IsActive);

        if (!currentUser.IsSuperAdmin)
        {
            warehouseQuery = warehouseQuery.Where(w =>
                currentUser.WarehouseIds.Contains(w.WarehouseId));
        }

        if (warehouseId.HasValue)
        {
            warehouseQuery = warehouseQuery.Where(w =>
                w.WarehouseId == warehouseId.Value);
        }

        var accessibleWarehouseIds = await warehouseQuery
            .Select(w => w.WarehouseId)
            .ToListAsync();

        if (warehouseId.HasValue &&
            accessibleWarehouseIds.Count == 0)
        {
            return NotFound(new
            {
                message = "Warehouse not found or you do not have access to it."
            });
        }

        var warehouseIdList = accessibleWarehouseIds;

        // -----------------------------------------
        // WAREHOUSE SUMMARY
        // -----------------------------------------

        var totalWarehouses = warehouseIdList.Count;

        var totalActiveBins = await _context.StorageBins
            .AsNoTracking()
            .CountAsync(b =>
                b.IsActive &&
                warehouseIdList.Contains(b.Zone.WarehouseId));

        var occupiedBins = await _context.StorageBins
            .AsNoTracking()
            .CountAsync(b =>
                b.IsActive &&
                warehouseIdList.Contains(b.Zone.WarehouseId) &&
                b.InventoryBalances.Any(balance =>
                    balance.QuantityOnHand > 0));

        var availableBins = totalActiveBins - occupiedBins;

        var binUtilization = totalActiveBins == 0
            ? 0
            : Math.Round(
                (decimal)occupiedBins / totalActiveBins * 100,
                2);

        // -----------------------------------------
        // INVENTORY SUMMARY
        // -----------------------------------------

        var inventoryRows = await _context.InventoryBalances
            .AsNoTracking()
            .Where(b =>
                warehouseIdList.Contains(b.Bin.Zone.WarehouseId))
            .Select(b => new
            {
                b.Lot.ItemId,
                b.Lot.LotId,
                b.Lot.ExpiryDate,
                b.QuantityOnHand,
                b.QuantityReserved
            })
            .ToListAsync();

        var totalQuantityOnHand = inventoryRows
            .Sum(x => x.QuantityOnHand);

        var totalQuantityReserved = inventoryRows
            .Sum(x => x.QuantityReserved);

        var totalAvailableQuantity =
            totalQuantityOnHand - totalQuantityReserved;

        var activeItemCount = await _context.Items
            .AsNoTracking()
            .CountAsync(i => i.IsActive);

        var stockedItemIds = inventoryRows
            .Where(x => x.QuantityOnHand > 0)
            .Select(x => x.ItemId)
            .Distinct()
            .ToHashSet();

        var stockedSkuCount = stockedItemIds.Count;

        // -----------------------------------------
        // LOW STOCK ALERTS
        // -----------------------------------------

        var activeItems = await _context.Items
            .AsNoTracking()
            .Where(i =>
                i.IsActive &&
                stockedItemIds.Contains(i.ItemId))
            .Select(i => new
            {
                i.ItemId,
                i.ItemCode,
                i.ItemName,
                i.ReorderLevel
            })
            .ToListAsync();

        var itemAvailableQuantities = inventoryRows
            .GroupBy(x => x.ItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(x =>
                    x.QuantityOnHand - x.QuantityReserved));

        var lowStockItems = activeItems
            .Where(item =>
                itemAvailableQuantities.TryGetValue(
                    item.ItemId, out var availableQuantity) &&
                availableQuantity <= item.ReorderLevel)
            .Select(item => new
            {
                item.ItemId,
                item.ItemCode,
                item.ItemName,
                item.ReorderLevel,
                AvailableQuantity =
                    itemAvailableQuantities[item.ItemId]
            })
            .ToList();

        // -----------------------------------------
        // LOT EXPIRY ALERTS
        // -----------------------------------------

        var today = DateOnly.FromDateTime(DateTime.Today);
        var expiryLimit = today.AddDays(30);

        var lotRows = inventoryRows
            .Where(x => x.QuantityOnHand > 0)
            .GroupBy(x => new
            {
                x.LotId,
                x.ItemId,
                x.ExpiryDate
            })
            .Select(group => new
            {
                group.Key.LotId,
                group.Key.ItemId,
                group.Key.ExpiryDate,
                QuantityOnHand = group.Sum(x => x.QuantityOnHand)
            })
            .ToList();

        var expiredLots = lotRows.Count(lot =>
            lot.ExpiryDate.HasValue &&
            lot.ExpiryDate.Value < today);

        var expiringLots = lotRows.Count(lot =>
            lot.ExpiryDate.HasValue &&
            lot.ExpiryDate.Value >= today &&
            lot.ExpiryDate.Value <= expiryLimit);

        // -----------------------------------------
        // RECEIVING WORKLOAD
        // -----------------------------------------

        var openReceipts = await _context.GoodsReceipts
            .AsNoTracking()
            .CountAsync(r =>
                warehouseIdList.Contains(r.WarehouseId) &&
                r.Status.ToUpper() != "COMPLETED" &&
                r.Status.ToUpper() != "CANCELLED" &&
                r.Status.ToUpper() != "POSTED");

        // -----------------------------------------
        // PUTAWAY WORKLOAD
        // -----------------------------------------

        var pendingPutawayTasks = await _context.PutawayTasks
            .AsNoTracking()
            .CountAsync(t =>
                warehouseIdList.Contains(
                    t.ToBin.Zone.WarehouseId) &&
                t.Status.ToUpper() != "COMPLETED" &&
                t.Status.ToUpper() != "CANCELLED");

        // -----------------------------------------
        // REPLENISHMENT WORKLOAD
        // -----------------------------------------

        var pendingReplenishmentTasks =
            await _context.ReplenishmentTasks
                .AsNoTracking()
                .CountAsync(t =>
                    warehouseIdList.Contains(t.WarehouseId) &&
                    t.Status.ToUpper() != "COMPLETED" &&
                    t.Status.ToUpper() != "CANCELLED");

        // -----------------------------------------
        // PRODUCTION WORKLOAD
        // -----------------------------------------

        var activeProductionOrders =
            await _context.ProductionOrders
                .AsNoTracking()
                .CountAsync(p =>
                    warehouseIdList.Contains(p.WarehouseId) &&
                    p.ProductionStatus.ToUpper() != "COMPLETED" &&
                    p.ProductionStatus.ToUpper() != "CANCELLED");

        // -----------------------------------------
        // RECENT INVENTORY TRANSACTIONS
        // -----------------------------------------

        var recentTransactions = await _context.InventoryTransactions
            .AsNoTracking()
            .Where(t =>
                t.InventoryTransactionLines.Any(line =>
                    (line.FromBin != null &&
                     warehouseIdList.Contains(
                         line.FromBin.Zone.WarehouseId))
                    ||
                    (line.ToBin != null &&
                     warehouseIdList.Contains(
                         line.ToBin.Zone.WarehouseId))))
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.TransactionId)
            .Take(10)
            .Select(t => new
            {
                t.TransactionId,
                t.TransactionNumber,
                t.TransactionType,
                t.TransactionDate,
                t.ReferenceNumber,
                t.Status,
                t.PostedAt,
                CreatedByName = t.CreatedByNavigation != null
                    ? t.CreatedByNavigation.FullName
                    : null,
                LineCount = t.InventoryTransactionLines.Count(),
                TotalQuantity = t.InventoryTransactionLines
                    .Select(line => (decimal?)line.Quantity)
                    .Sum() ?? 0
            })
            .ToListAsync();

        // -----------------------------------------
        // RESPONSE
        // -----------------------------------------

        return Ok(new
        {
            GeneratedAt = DateTime.UtcNow,

            WarehouseScope = new
            {
                IsAllWarehouses = currentUser.IsSuperAdmin &&
                                  !warehouseId.HasValue,
                WarehouseIds = warehouseIdList,
                TotalWarehouses = totalWarehouses
            },

            Inventory = new
            {
                ActiveItems = activeItemCount,
                StockedSkus = stockedSkuCount,
                TotalQuantityOnHand = totalQuantityOnHand,
                TotalQuantityReserved = totalQuantityReserved,
                TotalAvailableQuantity = totalAvailableQuantity
            },

            WarehouseUtilization = new
            {
                TotalBins = totalActiveBins,
                OccupiedBins = occupiedBins,
                AvailableBins = availableBins,
                UtilizationPercentage = binUtilization
            },

            Alerts = new
            {
                LowStockItems = lowStockItems.Count,
                ExpiredLots = expiredLots,
                ExpiringLotsWithin30Days = expiringLots
            },

            Workload = new
            {
                OpenReceipts = openReceipts,
                PendingPutawayTasks = pendingPutawayTasks,
                PendingReplenishmentTasks =
                    pendingReplenishmentTasks,
                ActiveProductionOrders = activeProductionOrders
            },

            RecentTransactions = recentTransactions
        });
    }
}
