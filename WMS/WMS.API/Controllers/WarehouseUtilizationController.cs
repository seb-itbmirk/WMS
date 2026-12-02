
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Controllers;

[Route("api/warehouse-utilization")]
[ApiController]
[Authorize]
public class WarehouseUtilizationController : ControllerBase
{
    private readonly WmsDbContext _context;

    public WarehouseUtilizationController(WmsDbContext context)
    {
        _context = context;
    }

    private bool TryGetCurrentUserId(out long userId)
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        return long.TryParse(userIdClaim, out userId);
    }

    private async Task<bool> IsSuperAdminAsync(long userId)
    {
        return await _context.AppUsers
            .Where(u => u.UserId == userId && u.IsActive)
            .AnyAsync(u => u.Roles.Any(r =>
                r.RoleName == "Super Admin"));
    }

    // GET: api/warehouse-utilization
    // GET: api/warehouse-utilization?warehouseId=1
    [HttpGet]
    [Authorize(Policy = "Permission:warehouses.view")]
    public async Task<IActionResult> GetWarehouseUtilization(
        [FromQuery] long? warehouseId = null)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        var isSuperAdmin = await IsSuperAdminAsync(userId);

        // Retrieve only warehouses accessible to the current user.
        var warehouseQuery = _context.Warehouses
            .AsNoTracking()
            .Where(w => w.IsActive);

        if (!isSuperAdmin)
        {
            warehouseQuery = warehouseQuery.Where(w =>
                _context.AppUsers
                    .Where(u => u.UserId == userId && u.IsActive)
                    .SelectMany(u => u.Warehouses)
                    .Any(assigned =>
                        assigned.WarehouseId == w.WarehouseId));
        }

        if (warehouseId.HasValue)
        {
            warehouseQuery = warehouseQuery.Where(w =>
                w.WarehouseId == warehouseId.Value);
        }

        var warehouses = await warehouseQuery
            .OrderBy(w => w.WarehouseCode)
            .Select(w => new
            {
                w.WarehouseId,
                w.WarehouseCode,
                w.WarehouseName,
                w.City
            })
            .ToListAsync();

        if (warehouseId.HasValue && warehouses.Count == 0)
        {
            return NotFound(new
            {
                message = "Warehouse not found or you do not have access to it."
            });
        }

        var warehouseIds = warehouses
            .Select(w => w.WarehouseId)
            .ToList();

        // Retrieve active bins and determine whether each bin
        // currently contains stock.
        var binRows = await _context.StorageBins
            .AsNoTracking()
            .Where(b =>
                b.IsActive &&
                warehouseIds.Contains(b.Zone.WarehouseId))
            .Select(b => new
            {
                b.BinId,
                b.BinCode,
                b.Zone.WarehouseId,
                b.Zone.ZoneCode,
                b.Zone.ZoneName,
                IsOccupied = b.InventoryBalances.Any(balance =>
                    balance.QuantityOnHand > 0)
            })
            .ToListAsync();

        var warehouseResults = warehouses.Select(warehouse =>
        {
            var warehouseBins = binRows
                .Where(b => b.WarehouseId == warehouse.WarehouseId)
                .ToList();

            var totalBins = warehouseBins.Count;
            var occupiedBins = warehouseBins.Count(b => b.IsOccupied);
            var availableBins = totalBins - occupiedBins;

            var utilizationPercentage = totalBins == 0
                ? 0
                : Math.Round(
                    (decimal)occupiedBins / totalBins * 100,
                    2);

            var zoneResults = warehouseBins
                .GroupBy(b => new
                {
                    b.ZoneCode,
                    b.ZoneName
                })
                .OrderBy(g => g.Key.ZoneCode)
                .Select(zone =>
                {
                    var zoneTotalBins = zone.Count();
                    var zoneOccupiedBins = zone.Count(b => b.IsOccupied);
                    var zoneAvailableBins =
                        zoneTotalBins - zoneOccupiedBins;

                    var zoneUtilization = zoneTotalBins == 0
                        ? 0
                        : Math.Round(
                            (decimal)zoneOccupiedBins /
                            zoneTotalBins * 100,
                            2);

                    return new
                    {
                        zone.Key.ZoneCode,
                        zone.Key.ZoneName,
                        TotalBins = zoneTotalBins,
                        OccupiedBins = zoneOccupiedBins,
                        AvailableBins = zoneAvailableBins,
                        UtilizationPercentage = zoneUtilization
                    };
                })
                .ToList();

            return new
            {
                warehouse.WarehouseId,
                warehouse.WarehouseCode,
                warehouse.WarehouseName,
                warehouse.City,
                TotalBins = totalBins,
                OccupiedBins = occupiedBins,
                AvailableBins = availableBins,
                UtilizationPercentage = utilizationPercentage,
                Zones = zoneResults
            };
        }).ToList();

        var overallTotalBins = warehouseResults.Sum(w => w.TotalBins);
        var overallOccupiedBins = warehouseResults.Sum(w => w.OccupiedBins);
        var overallAvailableBins = warehouseResults.Sum(w => w.AvailableBins);

        var overallUtilization = overallTotalBins == 0
            ? 0
            : Math.Round(
                (decimal)overallOccupiedBins / overallTotalBins * 100,
                2);

        return Ok(new
        {
            Summary = new
            {
                TotalWarehouses = warehouseResults.Count,
                TotalBins = overallTotalBins,
                OccupiedBins = overallOccupiedBins,
                AvailableBins = overallAvailableBins,
                UtilizationPercentage = overallUtilization
            },
            Warehouses = warehouseResults
        });
    }
}
