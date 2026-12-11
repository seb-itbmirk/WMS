
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.DTOs.SalesOrders;
using WMS.API.Models;

namespace WMS.API.Controllers;

[Route("api/sales-orders")]
[ApiController]
public class SalesOrdersController : ControllerBase
{
    private readonly WmsDbContext _context;

    public SalesOrdersController(WmsDbContext context)
    {
        _context = context;
    }

    // GET: api/sales-orders
    [HttpGet]
    [Authorize(Policy = "Permission:outbound.view")]
    public async Task<IActionResult> GetAll()
    {
        var orders = await _context.SalesOrders
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Warehouse)
            .Include(s => s.SalesOrderLines)
                .ThenInclude(l => l.Item)
            .Include(s => s.SalesOrderLines)
                .ThenInclude(l => l.Uom)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync();

        return Ok(orders.Select(MapToResponse));
    }

    // GET: api/sales-orders/1
    [HttpGet("{id:long}")]
    [Authorize(Policy = "Permission:outbound.view")]
    public async Task<IActionResult> GetById(long id)
    {
        var order = await _context.SalesOrders
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Warehouse)
            .Include(s => s.SalesOrderLines)
                .ThenInclude(l => l.Item)
            .Include(s => s.SalesOrderLines)
                .ThenInclude(l => l.Uom)
            .FirstOrDefaultAsync(s => s.SalesOrderId == id);

        if (order == null)
        {
            return NotFound(new
            {
                message = "Sales order not found."
            });
        }

        return Ok(MapToResponse(order));
    }

    // POST: api/sales-orders
    [HttpPost]
    [Authorize(Policy = "Permission:outbound.pick")]
    public async Task<IActionResult> Create(CreateSalesOrderDto dto)
    {
        if (dto.Lines == null || dto.Lines.Count == 0)
        {
            return BadRequest(new
            {
                message = "A sales order must contain at least one item."
            });
        }

        if (dto.OrderDate == default)
        {
            return BadRequest(new
            {
                message = "Order date is required."
            });
        }

        if (dto.RequestedDeliveryDate.HasValue &&
            dto.RequestedDeliveryDate.Value < dto.OrderDate)
        {
            return BadRequest(new
            {
                message = "Requested delivery date cannot be earlier than the order date."
            });
        }

        var validationResult = await ValidateReferences(dto);

        if (validationResult != null)
        {
            return validationResult;
        }

        long? createdBy = null;

        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (long.TryParse(userIdClaim, out var parsedUserId))
        {
            createdBy = parsedUserId;
        }

        var order = new SalesOrder
        {
            SalesOrderNumber = "PENDING",
            CustomerId = dto.CustomerId,
            WarehouseId = dto.WarehouseId,
            OrderDate = dto.OrderDate,
            RequestedDeliveryDate = dto.RequestedDeliveryDate,
            Status = "DRAFT",
            Remarks = NormalizeOptionalValue(dto.Remarks),
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        foreach (var lineDto in dto.Lines)
        {
            order.SalesOrderLines.Add(new SalesOrderLine
            {
                ItemId = lineDto.ItemId,
                OrderedQuantity = lineDto.OrderedQuantity,
                UomId = lineDto.UomId,
                Remarks = NormalizeOptionalValue(lineDto.Remarks),
                CreatedAt = DateTime.UtcNow
            });
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        _context.SalesOrders.Add(order);

        await _context.SaveChangesAsync();

        order.SalesOrderNumber =
            $"SO-{order.OrderDate:yyyyMMdd}-{order.SalesOrderId:D6}";

        await _context.SaveChangesAsync();

        await transaction.CommitAsync();

        var createdOrder = await GetOrderForResponse(order.SalesOrderId);

        return CreatedAtAction(
            nameof(GetById),
            new { id = order.SalesOrderId },
            createdOrder
        );
    }

    // PUT: api/sales-orders/1
    // Only DRAFT sales orders can be updated.
    [HttpPut("{id:long}")]
    [Authorize(Policy = "Permission:outbound.pick")]
    public async Task<IActionResult> Update(
        long id,
        CreateSalesOrderDto dto)
    {
        var order = await _context.SalesOrders
            .Include(s => s.SalesOrderLines)
            .FirstOrDefaultAsync(s => s.SalesOrderId == id);

        if (order == null)
        {
            return NotFound(new
            {
                message = "Sales order not found."
            });
        }

        if (order.Status != "DRAFT")
        {
            return BadRequest(new
            {
                message = "Only draft sales orders can be updated."
            });
        }

        if (dto.Lines == null || dto.Lines.Count == 0)
        {
            return BadRequest(new
            {
                message = "A sales order must contain at least one item."
            });
        }

        if (dto.OrderDate == default)
        {
            return BadRequest(new
            {
                message = "Order date is required."
            });
        }

        if (dto.RequestedDeliveryDate.HasValue &&
            dto.RequestedDeliveryDate.Value < dto.OrderDate)
        {
            return BadRequest(new
            {
                message = "Requested delivery date cannot be earlier than the order date."
            });
        }

        var validationResult = await ValidateReferences(dto);

        if (validationResult != null)
        {
            return validationResult;
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        order.CustomerId = dto.CustomerId;
        order.WarehouseId = dto.WarehouseId;
        order.OrderDate = dto.OrderDate;
        order.RequestedDeliveryDate = dto.RequestedDeliveryDate;
        order.Remarks = NormalizeOptionalValue(dto.Remarks);
        order.UpdatedAt = DateTime.UtcNow;

        // Replace existing order lines.
        _context.SalesOrderLines.RemoveRange(order.SalesOrderLines);

        order.SalesOrderLines.Clear();

        foreach (var lineDto in dto.Lines)
        {
            order.SalesOrderLines.Add(new SalesOrderLine
            {
                SalesOrderId = order.SalesOrderId,
                ItemId = lineDto.ItemId,
                OrderedQuantity = lineDto.OrderedQuantity,
                UomId = lineDto.UomId,
                Remarks = NormalizeOptionalValue(lineDto.Remarks),
                CreatedAt = DateTime.UtcNow
            });
        }

        await _context.SaveChangesAsync();

        await transaction.CommitAsync();

        var updatedOrder = await GetOrderForResponse(order.SalesOrderId);

        return Ok(updatedOrder);
    }

    // Validate customer, warehouse, items and UOMs.
    private async Task<IActionResult?> ValidateReferences(
        CreateSalesOrderDto dto)
    {
        var customerExists = await _context.Customers
            .AnyAsync(c =>
                c.CustomerId == dto.CustomerId &&
                c.IsActive);

        if (!customerExists)
        {
            return BadRequest(new
            {
                message = "Selected customer does not exist or is inactive."
            });
        }

        var warehouseExists = await _context.Warehouses
            .AnyAsync(w =>
                w.WarehouseId == dto.WarehouseId &&
                w.IsActive);

        if (!warehouseExists)
        {
            return BadRequest(new
            {
                message = "Selected warehouse does not exist or is inactive."
            });
        }

        foreach (var line in dto.Lines)
        {
            if (line.OrderedQuantity <= 0)
            {
                return BadRequest(new
                {
                    message = "Ordered quantity must be greater than zero."
                });
            }

            var itemExists = await _context.Items
                .AnyAsync(i =>
                    i.ItemId == line.ItemId &&
                    i.IsActive);

            if (!itemExists)
            {
                return BadRequest(new
                {
                    message = $"Item ID {line.ItemId} does not exist or is inactive."
                });
            }

            var uomExists = await _context.UnitsOfMeasures
                .AnyAsync(u =>
                    u.UomId == line.UomId &&
                    u.IsActive);

            if (!uomExists)
            {
                return BadRequest(new
                {
                    message = $"Unit of measure ID {line.UomId} does not exist or is inactive."
                });
            }
        }

        return null;
    }

    // Retrieve an order with all related information.
    private async Task<SalesOrderResponseDto?> GetOrderForResponse(long id)
    {
        var order = await _context.SalesOrders
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Warehouse)
            .Include(s => s.SalesOrderLines)
                .ThenInclude(l => l.Item)
            .Include(s => s.SalesOrderLines)
                .ThenInclude(l => l.Uom)
            .FirstOrDefaultAsync(s => s.SalesOrderId == id);

        return order == null ? null : MapToResponse(order);
    }

    // Convert model to response DTO.
    private static SalesOrderResponseDto MapToResponse(SalesOrder order)
    {
        return new SalesOrderResponseDto
        {
            SalesOrderId = order.SalesOrderId,
            SalesOrderNumber = order.SalesOrderNumber,

            CustomerId = order.CustomerId,
            CustomerCode = order.Customer.CustomerCode,
            CustomerName = order.Customer.CustomerName,

            WarehouseId = order.WarehouseId,
            WarehouseCode = order.Warehouse.WarehouseCode,
            WarehouseName = order.Warehouse.WarehouseName,

            OrderDate = order.OrderDate,
            RequestedDeliveryDate = order.RequestedDeliveryDate,

            Status = order.Status,
            Remarks = order.Remarks,
            CreatedBy = order.CreatedBy,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,

            Lines = order.SalesOrderLines
                .OrderBy(l => l.SalesOrderLineId)
                .Select(l => new SalesOrderLineResponseDto
                {
                    SalesOrderLineId = l.SalesOrderLineId,
                    ItemId = l.ItemId,
                    ItemCode = l.Item.ItemCode,
                    ItemName = l.Item.ItemName,
                    OrderedQuantity = l.OrderedQuantity,
                    UomId = l.UomId,
                    UomCode = l.Uom.UomCode,
                    UomName = l.Uom.UomName,
                    Remarks = l.Remarks
                })
                .ToList()
        };
    }

    private static string? NormalizeOptionalValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }
}
