using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WMS.API.Data;
using WMS.API.Models;

namespace WMS.API.Controllers;

[Route("api/sales-orders/{salesOrderId:long}/allocation")]
[ApiController]
public class SalesOrderAllocationController : ControllerBase
{
    private const string ReferenceType = "SALES_ORDER";

    private readonly WmsDbContext _context;
    private readonly ILogger<SalesOrderAllocationController> _logger;

    public SalesOrderAllocationController(
        WmsDbContext context,
        ILogger<SalesOrderAllocationController> logger)
    {
        _context = context;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(Policy = "Permission:outbound.view")]
    public async Task<IActionResult> GetAllocations(long salesOrderId)
    {
        var orderExists = await _context.SalesOrders
            .AnyAsync(s => s.SalesOrderId == salesOrderId);

        if (!orderExists)
            return NotFound(new { message = "Sales order not found." });

        var reservations = await _context.InventoryReservations
            .AsNoTracking()
            .Where(r =>
                r.ReferenceType == ReferenceType &&
                r.ReferenceId == salesOrderId)
            .Include(r => r.Lot)
                .ThenInclude(l => l.Item)
            .Include(r => r.Bin)
                .ThenInclude(b => b.Zone)
            .OrderBy(r => r.Lot.ExpiryDate)
            .ThenBy(r => r.Lot.ReceivedDate)
            .Select(r => new
            {
                r.ReservationId,
                r.LotId,
                r.Lot.BatchCode,
                r.Lot.ItemId,
                r.Lot.Item.ItemCode,
                r.Lot.Item.ItemName,
                r.Lot.ExpiryDate,
                r.BinId,
                r.Bin.BinCode,
                r.Bin.Zone.ZoneCode,
                r.ReservedQuantity,
                r.Status,
                r.CreatedAt
            })
            .ToListAsync();

        return Ok(reservations);
    }

    [HttpPost]
    [Authorize(Policy = "Permission:outbound.pick")]
    public async Task<IActionResult> Allocate(long salesOrderId)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        try
        {
            var order = await _context.SalesOrders
                .Include(s => s.Warehouse)
                .Include(s => s.SalesOrderLines)
                    .ThenInclude(l => l.Item)
                .FirstOrDefaultAsync(s =>
                    s.SalesOrderId == salesOrderId);

            if (order == null)
                return await RollbackAndReturn(
                    transaction,
                    NotFound(new { message = "Sales order not found." }));

            if (order.Status != "DRAFT")
                return await RollbackAndReturn(
                    transaction,
                    BadRequest(new
                    {
                        message = "Only draft sales orders can be allocated.",
                        currentStatus = order.Status
                    }));

            if (order.Warehouse == null || !order.Warehouse.IsActive)
                return await RollbackAndReturn(
                    transaction,
                    BadRequest(new
                    {
                        message = "The selected warehouse is inactive or unavailable."
                    }));

            if (!order.SalesOrderLines.Any())
                return await RollbackAndReturn(
                    transaction,
                    BadRequest(new
                    {
                        message = "Sales order has no item lines."
                    }));

            var existingReservations = await _context.InventoryReservations
                .AnyAsync(r =>
                    r.ReferenceType == ReferenceType &&
                    r.ReferenceId == salesOrderId &&
                    r.Status == "ACTIVE");

            if (existingReservations)
                return await RollbackAndReturn(
                    transaction,
                    Conflict(new
                    {
                        message = "This sales order already has active inventory reservations."
                    }));

            var createdBy = long.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var userId)
                    ? userId
                    : (long?)null;

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var allocationResults = new List<object>();

            foreach (var line in order.SalesOrderLines)
            {
                var item = line.Item;

                if (item == null || !item.IsActive)
                    return await RollbackAndReturn(
                        transaction,
                        BadRequest(new
                        {
                            message = "An item on this order is inactive or unavailable.",
                            itemId = line.ItemId
                        }));

                if (line.OrderedQuantity <= 0)
                    return await RollbackAndReturn(
                        transaction,
                        BadRequest(new
                        {
                            message = $"Invalid ordered quantity for {item.ItemCode}."
                        }));

                var conversionResult = await ConvertToBaseUom(
                    line.UomId,
                    item.BaseUomId,
                    line.OrderedQuantity);

                if (conversionResult.Error != null)
                    return await RollbackAndReturn(
                        transaction,
                        BadRequest(new
                        {
                            message = conversionResult.Error,
                            itemCode = item.ItemCode,
                            orderUomId = line.UomId,
                            baseUomId = item.BaseUomId
                        }));

                var requiredBaseQuantity = conversionResult.Quantity;

                if (requiredBaseQuantity <= 0)
                    return await RollbackAndReturn(
                        transaction,
                        BadRequest(new
                        {
                            message = $"Invalid converted quantity for {item.ItemCode}."
                        }));

                var balances = await _context.InventoryBalances
                    .Include(b => b.Lot)
                    .Include(b => b.Bin)
                        .ThenInclude(b => b.Zone)
                    .Where(b =>
                        b.Lot.ItemId == line.ItemId &&
                        b.Bin.Zone.WarehouseId == order.WarehouseId &&
                        b.Bin.IsActive &&
                        b.StockStatus == "AVAILABLE" &&
                        b.Lot.QualityStatus == "APPROVED" &&
                        b.QuantityOnHand > b.QuantityReserved &&
                        (
                            !b.Lot.ExpiryDate.HasValue ||
                            b.Lot.ExpiryDate.Value >= today
                        ) &&
                        (
                            !item.RequiresExpiry ||
                            b.Lot.ExpiryDate.HasValue
                        ))
                    .ToListAsync();

                if (item.StockRotationMethod == "FIFO")
                {
                    balances = balances
                        .OrderBy(b => b.Lot.ReceivedDate)
                        .ThenBy(b => b.Lot.LotId)
                        .ThenBy(b => b.BinId)
                        .ToList();
                }
                else if (item.StockRotationMethod == "FEFO")
                {
                    balances = balances
                        .OrderBy(b => b.Lot.ExpiryDate.HasValue ? 0 : 1)
                        .ThenBy(b => b.Lot.ExpiryDate)
                        .ThenBy(b => b.Lot.ReceivedDate)
                        .ThenBy(b => b.Lot.LotId)
                        .ThenBy(b => b.BinId)
                        .ToList();
                }
                else
                {
                    return await RollbackAndReturn(
                        transaction,
                        BadRequest(new
                        {
                            message = $"Unsupported stock rotation method for {item.ItemCode}.",
                            stockRotationMethod = item.StockRotationMethod
                        }));
                }

                var availableTotal = balances.Sum(b =>
                    b.QuantityOnHand - b.QuantityReserved);

                if (availableTotal < requiredBaseQuantity)
                {
                    return await RollbackAndReturn(
                        transaction,
                        BadRequest(new
                        {
                            message = "Insufficient available inventory. No stock was allocated.",
                            itemCode = item.ItemCode,
                            itemName = item.ItemName,
                            orderedQuantity = line.OrderedQuantity,
                            orderUomId = line.UomId,
                            requiredBaseQuantity,
                            availableBaseQuantity = availableTotal,
                            baseUomId = item.BaseUomId,
                            shortageBaseQuantity =
                                requiredBaseQuantity - availableTotal
                        }));
                }

                var remainingQuantity = requiredBaseQuantity;

                foreach (var balance in balances)
                {
                    if (remainingQuantity <= 0)
                        break;

                    var availableQuantity =
                        balance.QuantityOnHand -
                        balance.QuantityReserved;

                    if (availableQuantity <= 0)
                        continue;

                    var reserveQuantity = Math.Min(
                        availableQuantity,
                        remainingQuantity);

                    balance.QuantityReserved += reserveQuantity;
                    balance.UpdatedAt = DateTime.UtcNow;

                    _context.InventoryReservations.Add(
                        new InventoryReservation
                        {
                            LotId = balance.LotId,
                            BinId = balance.BinId,
                            ReferenceType = ReferenceType,
                            ReferenceId = salesOrderId,
                            ReservedQuantity = reserveQuantity,
                            Status = "ACTIVE",
                            CreatedAt = DateTime.UtcNow,
                            CreatedBy = createdBy
                        });

                    allocationResults.Add(new
                    {
                        itemId = item.ItemId,
                        itemCode = item.ItemCode,
                        lotId = balance.LotId,
                        batchCode = balance.Lot.BatchCode,
                        expiryDate = balance.Lot.ExpiryDate,
                        binId = balance.BinId,
                        binCode = balance.Bin.BinCode,
                        reservedQuantity = reserveQuantity,
                        baseUomId = item.BaseUomId
                    });

                    remainingQuantity -= reserveQuantity;
                }

                if (remainingQuantity > 0)
                    return await RollbackAndReturn(
                        transaction,
                        Conflict(new
                        {
                            message = "Inventory changed during allocation. Please retry."
                        }));
            }

            order.Status = "ALLOCATED";
            order.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = "Sales order successfully allocated.",
                salesOrderId = order.SalesOrderId,
                salesOrderNumber = order.SalesOrderNumber,
                status = order.Status,
                allocations = allocationResults
            });
        }
        catch (PostgresException ex) when (ex.SqlState == "40001")
        {
            await transaction.RollbackAsync();

            _logger.LogWarning(
                ex,
                "Serialization conflict while allocating sales order {SalesOrderId}",
                salesOrderId);

            return Conflict(new
            {
                message = "Inventory was modified by another transaction. Please retry the allocation."
            });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(
                ex,
                "Error allocating sales order {SalesOrderId}",
                salesOrderId);

            return StatusCode(500, new
            {
                message = "An error occurred during inventory allocation. The transaction was rolled back."
            });
        }
    }

    [HttpDelete]
    [Authorize(Policy = "Permission:outbound.pick")]
    public async Task<IActionResult> ReleaseAllocations(long salesOrderId)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        try
        {
            var order = await _context.SalesOrders
                .FirstOrDefaultAsync(s =>
                    s.SalesOrderId == salesOrderId);

            if (order == null)
                return await RollbackAndReturn(
                    transaction,
                    NotFound(new { message = "Sales order not found." }));

            if (order.Status != "ALLOCATED")
                return await RollbackAndReturn(
                    transaction,
                    BadRequest(new
                    {
                        message = "Only allocated sales orders can release reservations.",
                        currentStatus = order.Status
                    }));

            var reservations = await _context.InventoryReservations
                .Where(r =>
                    r.ReferenceType == ReferenceType &&
                    r.ReferenceId == salesOrderId &&
                    r.Status == "ACTIVE")
                .ToListAsync();

            if (!reservations.Any())
                return await RollbackAndReturn(
                    transaction,
                    Conflict(new
                    {
                        message = "The sales order is marked as allocated but has no active inventory reservations."
                    }));

            // Aggregate quantities by exact lot/bin combination.
            var reservationGroups = reservations
                .GroupBy(r => new { r.LotId, r.BinId })
                .Select(g => new
                {
                    g.Key.LotId,
                    g.Key.BinId,
                    Quantity = g.Sum(r => r.ReservedQuantity)
                })
                .ToList();

            if (reservationGroups.Any(g => g.Quantity <= 0))
                return await RollbackAndReturn(
                    transaction,
                    Conflict(new
                    {
                        message = "Invalid reservation quantities were found."
                    }));

            var lotIds = reservationGroups
                .Select(g => g.LotId)
                .Distinct()
                .ToList();

            var binIds = reservationGroups
                .Select(g => g.BinId)
                .Distinct()
                .ToList();

            var balances = await _context.InventoryBalances
                .Where(b =>
                    lotIds.Contains(b.LotId) &&
                    binIds.Contains(b.BinId) &&
                    b.StockStatus == "AVAILABLE")
                .ToListAsync();

            var balanceLookup = balances.ToDictionary(
                b => (b.LotId, b.BinId));

            foreach (var group in reservationGroups)
            {
                if (!balanceLookup.TryGetValue(
                    (group.LotId, group.BinId),
                    out var balance))
                {
                    return await RollbackAndReturn(
                        transaction,
                        Conflict(new
                        {
                            message = "The AVAILABLE inventory balance associated with a reservation could not be found.",
                            lotId = group.LotId,
                            binId = group.BinId
                        }));
                }

                if (balance.QuantityReserved < group.Quantity)
                {
                    return await RollbackAndReturn(
                        transaction,
                        Conflict(new
                        {
                            message = "Inventory reserved quantity is inconsistent.",
                            lotId = group.LotId,
                            binId = group.BinId,
                            requiredReleaseQuantity = group.Quantity,
                            balanceReservedQuantity = balance.QuantityReserved
                        }));
                }

                balance.QuantityReserved -= group.Quantity;
                balance.UpdatedAt = DateTime.UtcNow;
            }

            foreach (var reservation in reservations)
                reservation.Status = "RELEASED";

            order.Status = "DRAFT";
            order.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = "Sales order inventory reservations successfully released.",
                salesOrderId = order.SalesOrderId,
                salesOrderNumber = order.SalesOrderNumber,
                status = order.Status,
                releasedReservations = reservations.Count,
                releasedBalanceGroups = reservationGroups.Count
            });
        }
        catch (PostgresException ex) when (ex.SqlState == "40001")
        {
            await transaction.RollbackAsync();

            _logger.LogWarning(
                ex,
                "Serialization conflict while releasing sales order {SalesOrderId}",
                salesOrderId);

            return Conflict(new
            {
                message = "Inventory was modified by another transaction. Please retry the release."
            });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(
                ex,
                "Error releasing sales order allocations {SalesOrderId}",
                salesOrderId);

            return StatusCode(500, new
            {
                message = "An error occurred while releasing inventory reservations. The transaction was rolled back."
            });
        }
    }

    private async Task<IActionResult> RollbackAndReturn(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        IActionResult result)
    {
        await transaction.RollbackAsync();
        return result;
    }

    private async Task<(decimal Quantity, string? Error)> ConvertToBaseUom(
        long fromUomId,
        long baseUomId,
        decimal quantity)
    {
        if (fromUomId == baseUomId)
            return (quantity, null);

        var directConversion = await _context.UomConversions
            .FirstOrDefaultAsync(c =>
                c.FromUomId == fromUomId &&
                c.ToUomId == baseUomId);

        if (directConversion != null)
        {
            if (directConversion.ConversionFactor <= 0)
                return (0, "Invalid UOM conversion factor.");

            return (
                quantity * directConversion.ConversionFactor,
                null);
        }

        var reverseConversion = await _context.UomConversions
            .FirstOrDefaultAsync(c =>
                c.FromUomId == baseUomId &&
                c.ToUomId == fromUomId);

        if (reverseConversion != null)
        {
            if (reverseConversion.ConversionFactor <= 0)
                return (0, "Invalid UOM conversion factor.");

            return (
                quantity / reverseConversion.ConversionFactor,
                null);
        }

        return (
            0,
            "No UOM conversion exists between the sales unit and the item's base unit.");
    }
}