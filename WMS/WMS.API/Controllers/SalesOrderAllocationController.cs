
using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.Models;

namespace WMS.API.Controllers;

[Route("api/sales-orders/{salesOrderId:long}/allocation")]
[ApiController]
public class SalesOrderAllocationController : ControllerBase
{
    private const string ReferenceType = "SALES_ORDER";

    private readonly WmsDbContext _context;

    public SalesOrderAllocationController(WmsDbContext context)
    {
        _context = context;
    }

    // GET: api/sales-orders/1/allocation
    [HttpGet]
    public async Task<IActionResult> GetAllocations(long salesOrderId)
    {
        var orderExists = await _context.SalesOrders
            .AnyAsync(s => s.SalesOrderId == salesOrderId);

        if (!orderExists)
        {
            return NotFound(new
            {
                message = "Sales order not found."
            });
        }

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

    // POST: api/sales-orders/1/allocation
    [HttpPost]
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
            {
                await transaction.RollbackAsync();

                return NotFound(new
                {
                    message = "Sales order not found."
                });
            }

            if (order.Status != "DRAFT")
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Only draft sales orders can be allocated.",
                    currentStatus = order.Status
                });
            }

            if (!order.Warehouse.IsActive)
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "The selected warehouse is inactive."
                });
            }

            if (!order.SalesOrderLines.Any())
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Sales order has no item lines."
                });
            }

            var existingReservations = await _context.InventoryReservations
                .AnyAsync(r =>
                    r.ReferenceType == ReferenceType &&
                    r.ReferenceId == salesOrderId &&
                    r.Status == "ACTIVE");

            if (existingReservations)
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "This sales order already has active inventory reservations."
                });
            }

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

                if (!item.IsActive)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = $"Item {item.ItemCode} is inactive.",
                        itemCode = item.ItemCode
                    });
                }

                if (line.OrderedQuantity <= 0)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = $"Invalid ordered quantity for {item.ItemCode}."
                    });
                }

                // Convert sales order quantity into the item's base UOM.
                var conversionResult = await ConvertToBaseUom(
                    line.UomId,
                    item.BaseUomId,
                    line.OrderedQuantity);

                if (conversionResult.Error != null)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = conversionResult.Error,
                        itemCode = item.ItemCode,
                        orderUomId = line.UomId,
                        baseUomId = item.BaseUomId
                    });
                }

                var requiredBaseQuantity = conversionResult.Quantity;

                // Retrieve eligible stock in the sales order warehouse.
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

                // Apply the item's stock rotation method.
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
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = $"Unsupported stock rotation method for {item.ItemCode}.",
                        stockRotationMethod = item.StockRotationMethod
                    });
                }

                var availableTotal = balances.Sum(b =>
                    b.QuantityOnHand - b.QuantityReserved);

                // Do not partially allocate an order.
                if (availableTotal < requiredBaseQuantity)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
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
                    });
                }

                var remainingQuantity = requiredBaseQuantity;

                foreach (var balance in balances)
                {
                    if (remainingQuantity <= 0)
                    {
                        break;
                    }

                    var availableQuantity =
                        balance.QuantityOnHand -
                        balance.QuantityReserved;

                    if (availableQuantity <= 0)
                    {
                        continue;
                    }

                    var reserveQuantity = Math.Min(
                        availableQuantity,
                        remainingQuantity);

                    // Update the inventory balance.
                    balance.QuantityReserved += reserveQuantity;
                    balance.UpdatedAt = DateTime.UtcNow;

                    // Record the reservation against the sales order.
                    var reservation = new InventoryReservation
                    {
                        LotId = balance.LotId,
                        BinId = balance.BinId,
                        ReferenceType = ReferenceType,
                        ReferenceId = order.SalesOrderId,
                        ReservedQuantity = reserveQuantity,
                        Status = "ACTIVE",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = createdBy
                    };

                    _context.InventoryReservations.Add(reservation);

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
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Inventory changed during allocation. Please retry."
                    });
                }
            }

            // Mark the entire order as allocated.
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
        catch (Exception)
        {
            await transaction.RollbackAsync();

            return StatusCode(500, new
            {
                message = "An error occurred during inventory allocation. The transaction was rolled back."
            });
        }
    }

    // DELETE: api/sales-orders/1/allocation
    // Release all active reservations for a draft or allocated order.
    [HttpDelete]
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
            {
                await transaction.RollbackAsync();

                return NotFound(new
                {
                    message = "Sales order not found."
                });
            }

            if (order.Status != "ALLOCATED")
            {
                await transaction.RollbackAsync();

                return BadRequest(new
                {
                    message = "Only allocated sales orders can release reservations.",
                    currentStatus = order.Status
                });
            }

            var reservations = await _context.InventoryReservations
                .Where(r =>
                    r.ReferenceType == ReferenceType &&
                    r.ReferenceId == salesOrderId &&
                    r.Status == "ACTIVE")
                .ToListAsync();

            var lotIds = reservations
                .Select(r => r.LotId)
                .Distinct()
                .ToList();

            var binIds = reservations
                .Select(r => r.BinId)
                .Distinct()
                .ToList();

            var balances = await _context.InventoryBalances
                .Where(b =>
                    lotIds.Contains(b.LotId) &&
                    binIds.Contains(b.BinId))
                .ToListAsync();

            var balanceLookup = balances.ToDictionary(
                b => (b.LotId, b.BinId));

            foreach (var reservation in reservations)
            {
                if (!balanceLookup.TryGetValue(
                    (reservation.LotId, reservation.BinId),
                    out var balance))
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "An inventory balance associated with a reservation could not be found.",
                        reservationId = reservation.ReservationId
                    });
                }

                if (balance.QuantityReserved < reservation.ReservedQuantity)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Inventory reserved quantity is inconsistent.",
                        reservationId = reservation.ReservationId
                    });
                }

                balance.QuantityReserved -= reservation.ReservedQuantity;
                balance.UpdatedAt = DateTime.UtcNow;

                reservation.Status = "RELEASED";
            }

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
                releasedReservations = reservations.Count
            });
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();

            return StatusCode(500, new
            {
                message = "An error occurred while releasing inventory reservations. The transaction was rolled back."
            });
        }
    }

    // Convert a quantity from the sales UOM to the item's base UOM.
    private async Task<(decimal Quantity, string? Error)> ConvertToBaseUom(
        long fromUomId,
        long baseUomId,
        decimal quantity)
    {
        if (fromUomId == baseUomId)
        {
            return (quantity, null);
        }

        var directConversion = await _context.UomConversions
            .FirstOrDefaultAsync(c =>
                c.FromUomId == fromUomId &&
                c.ToUomId == baseUomId);

        if (directConversion != null)
        {
            if (directConversion.ConversionFactor <= 0)
            {
                return (0, "Invalid UOM conversion factor.");
            }

            return (
                quantity * directConversion.ConversionFactor,
                null
            );
        }

        var reverseConversion = await _context.UomConversions
            .FirstOrDefaultAsync(c =>
                c.FromUomId == baseUomId &&
                c.ToUomId == fromUomId);

        if (reverseConversion != null)
        {
            if (reverseConversion.ConversionFactor <= 0)
            {
                return (0, "Invalid UOM conversion factor.");
            }

            return (
                quantity / reverseConversion.ConversionFactor,
                null
            );
        }

        return (
            0,
            "No UOM conversion exists between the sales unit and the item's base unit."
        );
    }
}
