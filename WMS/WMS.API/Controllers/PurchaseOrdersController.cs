
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using WMS.API.Data;
using WMS.API.DTOs.PurchaseOrders;
using WMS.API.Models;

namespace WMS.API.Controllers
{
    [Route("api/purchase-orders")]
    [ApiController]
    public class PurchaseOrdersController : ControllerBase
    {
        private readonly WmsDbContext _context;

        public PurchaseOrdersController(WmsDbContext context)
        {
            _context = context;
        }

        private bool TryGetCurrentUserId(out long userId)
        {
            return long.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out userId);
        }

        private static bool CanEdit(string status)
        {
            return status == "DRAFT" || status == "REJECTED";
        }

        // GET: api/purchase-orders
        [Authorize(Policy = "Permission:purchasing.view")]
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var purchaseOrders = await _context.PurchaseOrders
                .OrderByDescending(po => po.OrderDate)
                .ThenByDescending(po => po.PurchaseOrderId)
                .Select(po => new
                {
                    po.PurchaseOrderId,
                    po.PoNumber,
                    po.SupplierId,
                    po.OrderDate,
                    po.ExpectedDeliveryDate,
                    po.Status,
                    po.CreatedAt,
                    po.SubmittedAt,
                    po.ApprovedBy,
                    po.ApprovedAt,
                    po.RejectedBy,
                    po.RejectedAt,
                    po.RejectionReason,
                    LineCount = po.PurchaseOrderLines.Count
                })
                .ToListAsync();

            return Ok(purchaseOrders);
        }

        // GET: api/purchase-orders/open-for-receiving
        [Authorize(Policy = "Permission:purchasing.view")]
        [HttpGet("open-for-receiving")]
        public async Task<IActionResult> GetOpenForReceiving()
        {
            var purchaseOrders = await _context.PurchaseOrders
                .Where(po =>
                    po.Status == "OPEN" ||
                    po.Status == "PARTIALLY_RECEIVED")
                .Select(po => new
                {
                    po.PurchaseOrderId,
                    po.PoNumber,
                    po.SupplierId,
                    po.OrderDate,
                    po.ExpectedDeliveryDate,
                    po.Status,

                    LineCount = po.PurchaseOrderLines.Count,

                    RemainingQuantity = po.PurchaseOrderLines.Sum(line =>
                        line.OrderedQuantity -
                        (line.GoodsReceiptLines
                            .Where(receiptLine =>
                                receiptLine.Receipt.Status == "POSTED")
                            .Sum(receiptLine =>
                                (decimal?)receiptLine.ReceivedQuantity) ?? 0m))
                })
                .Where(po => po.RemainingQuantity > 0)
                .OrderBy(po => po.ExpectedDeliveryDate)
                .ThenBy(po => po.PoNumber)
                .ToListAsync();

            return Ok(purchaseOrders);
        }

        // GET: api/purchase-orders/1
        [Authorize(Policy = "Permission:purchasing.view")]
        [HttpGet("{id:long}")]
        public async Task<IActionResult> GetById(long id)
        {
            var purchaseOrder = await _context.PurchaseOrders
                .Where(po => po.PurchaseOrderId == id)
                .Select(po => new
                {
                    po.PurchaseOrderId,
                    po.PoNumber,
                    po.SupplierId,
                    po.OrderDate,
                    po.ExpectedDeliveryDate,
                    po.Status,
                    po.CreatedAt,
                    po.SubmittedAt,
                    po.ApprovedBy,
                    po.ApprovedAt,
                    po.RejectedBy,
                    po.RejectedAt,
                    po.RejectionReason,

                    Lines = po.PurchaseOrderLines
                        .OrderBy(line => line.PoLineId)
                        .Select(line => new
                        {
                            line.PoLineId,
                            line.ItemId,
                            ItemCode = line.Item.ItemCode,
                            ItemName = line.Item.ItemName,
                            line.OrderedQuantity,
                            line.UomId,
                            UomCode = line.Uom.UomCode,
                            line.UnitCost,

                            ReceivedQuantity =
                                line.GoodsReceiptLines
                                    .Where(receiptLine =>
                                        receiptLine.Receipt.Status == "POSTED")
                                    .Sum(receiptLine =>
                                        (decimal?)receiptLine.ReceivedQuantity) ?? 0m,

                            RemainingQuantity =
                                line.OrderedQuantity -
                                (line.GoodsReceiptLines
                                    .Where(receiptLine =>
                                        receiptLine.Receipt.Status == "POSTED")
                                    .Sum(receiptLine =>
                                        (decimal?)receiptLine.ReceivedQuantity) ?? 0m)
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    message = "Purchase order not found."
                });
            }

            return Ok(purchaseOrder);
        }

        // POST: api/purchase-orders
        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] CreatePurchaseOrderDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.PoNumber))
            {
                return BadRequest(new
                {
                    message = "Purchase order number is required."
                });
            }

            if (dto.OrderDate == default)
            {
                return BadRequest(new
                {
                    message = "Order date is required."
                });
            }

            if (dto.ExpectedDeliveryDate.HasValue &&
                dto.ExpectedDeliveryDate.Value < dto.OrderDate)
            {
                return BadRequest(new
                {
                    message = "Expected delivery date cannot be earlier than order date."
                });
            }

            if (dto.Lines == null || !dto.Lines.Any())
            {
                return BadRequest(new
                {
                    message = "A purchase order must contain at least one item."
                });
            }

            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Unauthorized(new { message = "Authenticated user ID is missing." });
            }

            var poNumber = dto.PoNumber.Trim();

            var duplicate = await _context.PurchaseOrders
                .AnyAsync(po => po.PoNumber == poNumber);

            if (duplicate)
            {
                return Conflict(new
                {
                    message = "Purchase order number already exists."
                });
            }

            var supplierExists = await _context.Suppliers
                .AnyAsync(s => s.SupplierId == dto.SupplierId);

            if (!supplierExists)
            {
                return BadRequest(new
                {
                    message = "Supplier does not exist."
                });
            }

            foreach (var line in dto.Lines)
            {
                if (line.OrderedQuantity <= 0)
                {
                    return BadRequest(new
                    {
                        message = "Every ordered quantity must be greater than zero."
                    });
                }

                if (line.UnitCost.HasValue && line.UnitCost.Value < 0)
                {
                    return BadRequest(new
                    {
                        message = "Unit cost cannot be negative."
                    });
                }

                var itemExists = await _context.Items
                    .AnyAsync(i => i.ItemId == line.ItemId && i.IsActive);

                if (!itemExists)
                {
                    return BadRequest(new
                    {
                        message = $"Item ID {line.ItemId} does not exist or is inactive."
                    });
                }

                var uomExists = await _context.UnitsOfMeasures
                    .AnyAsync(u => u.UomId == line.UomId && u.IsActive);

                if (!uomExists)
                {
                    return BadRequest(new
                    {
                        message = $"Unit of measure ID {line.UomId} does not exist or is inactive."
                    });
                }
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var purchaseOrder = new PurchaseOrder
                {
                    PoNumber = poNumber,
                    SupplierId = dto.SupplierId,
                    OrderDate = dto.OrderDate,
                    ExpectedDeliveryDate = dto.ExpectedDeliveryDate,
                    Status = "DRAFT",
                    CreatedBy = currentUserId,
                    CreatedAt = DateTime.UtcNow
                };

                foreach (var line in dto.Lines)
                {
                    purchaseOrder.PurchaseOrderLines.Add(
                        new PurchaseOrderLine
                        {
                            ItemId = line.ItemId,
                            OrderedQuantity = line.OrderedQuantity,
                            UomId = line.UomId,
                            UnitCost = line.UnitCost
                        });
                }

                _context.PurchaseOrders.Add(purchaseOrder);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return CreatedAtAction(
                    nameof(GetById),
                    new { id = purchaseOrder.PurchaseOrderId },
                    new
                    {
                        message = "Purchase order created successfully.",
                        purchaseOrder.PurchaseOrderId,
                        purchaseOrder.PoNumber,
                        purchaseOrder.SupplierId,
                        purchaseOrder.OrderDate,
                        purchaseOrder.ExpectedDeliveryDate,
                        purchaseOrder.Status,
                        LineCount = purchaseOrder.PurchaseOrderLines.Count
                    });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // POST: api/purchase-orders/1/release
        // Kept for compatibility. A PO must now pass the approval workflow.
        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpPost("{id:long}/release")]
        public async Task<IActionResult> Release(long id)
        {
            var purchaseOrder = await _context.PurchaseOrders
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
            {
                return NotFound(new { message = "Purchase order not found." });
            }

            if (purchaseOrder.Status == "OPEN" ||
                purchaseOrder.Status == "PARTIALLY_RECEIVED")
            {
                return Ok(new
                {
                    message = "Purchase order is already released for receiving.",
                    purchaseOrder.PurchaseOrderId,
                    purchaseOrder.PoNumber,
                    purchaseOrder.Status
                });
            }

            return BadRequest(new
            {
                message = "Purchase orders can no longer be released directly. Submit the PO for approval and have an authorized approver approve it."
            });
        }

        // PUT: api/purchase-orders/1
        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpPut("{id:long}")]
        public async Task<IActionResult> Update(
            long id,
            [FromBody] UpdatePurchaseOrderDto dto)
        {
            var purchaseOrder = await _context.PurchaseOrders
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    message = "Purchase order not found."
                });
            }

            if (!CanEdit(purchaseOrder.Status))
            {
                return BadRequest(new
                {
                    message = "Only draft or rejected purchase orders can be updated."
                });
            }

            if (string.IsNullOrWhiteSpace(dto.PoNumber))
            {
                return BadRequest(new
                {
                    message = "Purchase order number is required."
                });
            }

            if (dto.OrderDate == default)
            {
                return BadRequest(new
                {
                    message = "Order date is required."
                });
            }

            if (dto.ExpectedDeliveryDate.HasValue &&
                dto.ExpectedDeliveryDate.Value < dto.OrderDate)
            {
                return BadRequest(new
                {
                    message = "Expected delivery date cannot be earlier than order date."
                });
            }

            var supplierExists = await _context.Suppliers
                .AnyAsync(s => s.SupplierId == dto.SupplierId);

            if (!supplierExists)
            {
                return BadRequest(new
                {
                    message = "Supplier does not exist."
                });
            }

            var poNumber = dto.PoNumber.Trim();

            var duplicate = await _context.PurchaseOrders
                .AnyAsync(po =>
                    po.PoNumber == poNumber &&
                    po.PurchaseOrderId != id);

            if (duplicate)
            {
                return Conflict(new
                {
                    message = "Purchase order number already exists."
                });
            }

            purchaseOrder.PoNumber = poNumber;
            purchaseOrder.SupplierId = dto.SupplierId;
            purchaseOrder.OrderDate = dto.OrderDate;
            purchaseOrder.ExpectedDeliveryDate = dto.ExpectedDeliveryDate;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order updated successfully.",
                purchaseOrder.PurchaseOrderId,
                purchaseOrder.PoNumber,
                purchaseOrder.SupplierId,
                purchaseOrder.OrderDate,
                purchaseOrder.ExpectedDeliveryDate,
                purchaseOrder.Status
            });
        }

        // POST: api/purchase-orders/1/lines
        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpPost("{id:long}/lines")]
        public async Task<IActionResult> AddLine(
            long id,
            [FromBody] CreatePurchaseOrderLineDto dto)
        {
            var purchaseOrder = await _context.PurchaseOrders
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    message = "Purchase order not found."
                });
            }

            if (!CanEdit(purchaseOrder.Status))
            {
                return BadRequest(new
                {
                    message = "Items can only be added to a draft or rejected purchase order."
                });
            }

            if (dto.OrderedQuantity <= 0)
            {
                return BadRequest(new
                {
                    message = "Ordered quantity must be greater than zero."
                });
            }

            if (dto.UnitCost.HasValue && dto.UnitCost.Value < 0)
            {
                return BadRequest(new
                {
                    message = "Unit cost cannot be negative."
                });
            }

            var itemExists = await _context.Items
                .AnyAsync(i => i.ItemId == dto.ItemId && i.IsActive);

            if (!itemExists)
            {
                return BadRequest(new
                {
                    message = "Item does not exist or is inactive."
                });
            }

            var uomExists = await _context.UnitsOfMeasures
                .AnyAsync(u => u.UomId == dto.UomId && u.IsActive);

            if (!uomExists)
            {
                return BadRequest(new
                {
                    message = "Unit of measure does not exist or is inactive."
                });
            }

            var line = new PurchaseOrderLine
            {
                PurchaseOrderId = id,
                ItemId = dto.ItemId,
                OrderedQuantity = dto.OrderedQuantity,
                UomId = dto.UomId,
                UnitCost = dto.UnitCost
            };

            _context.PurchaseOrderLines.Add(line);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order item added successfully.",
                line.PoLineId,
                line.PurchaseOrderId,
                line.ItemId,
                line.OrderedQuantity,
                line.UomId,
                line.UnitCost
            });
        }

        // PUT: api/purchase-orders/1/lines/1
        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpPut("{id:long}/lines/{lineId:long}")]
        public async Task<IActionResult> UpdateLine(
            long id,
            long lineId,
            [FromBody] UpdatePurchaseOrderLineDto dto)
        {
            var purchaseOrder = await _context.PurchaseOrders
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    message = "Purchase order not found."
                });
            }

            if (!CanEdit(purchaseOrder.Status))
            {
                return BadRequest(new
                {
                    message = "Only items on draft or rejected purchase orders can be updated."
                });
            }

            var line = await _context.PurchaseOrderLines
                .FirstOrDefaultAsync(line =>
                    line.PoLineId == lineId &&
                    line.PurchaseOrderId == id);

            if (line == null)
            {
                return NotFound(new
                {
                    message = "Purchase order item not found."
                });
            }

            if (dto.OrderedQuantity <= 0)
            {
                return BadRequest(new
                {
                    message = "Ordered quantity must be greater than zero."
                });
            }

            if (dto.UnitCost.HasValue && dto.UnitCost.Value < 0)
            {
                return BadRequest(new
                {
                    message = "Unit cost cannot be negative."
                });
            }

            var itemExists = await _context.Items
                .AnyAsync(i => i.ItemId == dto.ItemId && i.IsActive);

            if (!itemExists)
            {
                return BadRequest(new
                {
                    message = "Item does not exist or is inactive."
                });
            }

            var uomExists = await _context.UnitsOfMeasures
                .AnyAsync(u => u.UomId == dto.UomId && u.IsActive);

            if (!uomExists)
            {
                return BadRequest(new
                {
                    message = "Unit of measure does not exist or is inactive."
                });
            }

            line.ItemId = dto.ItemId;
            line.OrderedQuantity = dto.OrderedQuantity;
            line.UomId = dto.UomId;
            line.UnitCost = dto.UnitCost;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order item updated successfully.",
                line.PoLineId,
                line.PurchaseOrderId,
                line.ItemId,
                line.OrderedQuantity,
                line.UomId,
                line.UnitCost
            });
        }

        // DELETE: api/purchase-orders/1/lines/1
        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpDelete("{id:long}/lines/{lineId:long}")]
        public async Task<IActionResult> DeleteLine(
            long id,
            long lineId)
        {
            var purchaseOrder = await _context.PurchaseOrders
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    message = "Purchase order not found."
                });
            }

            if (!CanEdit(purchaseOrder.Status))
            {
                return BadRequest(new
                {
                    message = "Items can only be removed from a draft or rejected purchase order."
                });
            }

            var line = await _context.PurchaseOrderLines
                .FirstOrDefaultAsync(line =>
                    line.PoLineId == lineId &&
                    line.PurchaseOrderId == id);

            if (line == null)
            {
                return NotFound(new
                {
                    message = "Purchase order item not found."
                });
            }

            _context.PurchaseOrderLines.Remove(line);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order item removed successfully."
            });
        }

        // GET: api/purchase-orders/pending-approval
        [Authorize(Policy = "Permission:purchasing.approve")]
        [HttpGet("pending-approval")]
        public async Task<IActionResult> GetPendingApproval()
        {
            var purchaseOrders = await _context.PurchaseOrders
                .Where(po => po.Status == "PENDING_APPROVAL")
                .OrderBy(po => po.SubmittedAt)
                .Select(po => new
                {
                    po.PurchaseOrderId,
                    po.PoNumber,
                    po.SupplierId,
                    SupplierName = po.Supplier.SupplierName,
                    po.OrderDate,
                    po.ExpectedDeliveryDate,
                    po.CreatedBy,
                    po.CreatedAt,
                    po.SubmittedAt,
                    po.Status,
                    LineCount = po.PurchaseOrderLines.Count,
                    TotalAmount = po.PurchaseOrderLines.Sum(line =>
                        (decimal?)((line.UnitCost ?? 0m) * line.OrderedQuantity)) ?? 0m
                })
                .ToListAsync();

            return Ok(purchaseOrders);
        }

        // POST: api/purchase-orders/{id}/submit-for-approval
        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpPost("{id:long}/submit-for-approval")]
        public async Task<IActionResult> SubmitForApproval(long id)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
                return Unauthorized(new { message = "Authenticated user ID is missing." });

            var purchaseOrder = await _context.PurchaseOrders
                .Include(po => po.PurchaseOrderLines)
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
                return NotFound(new { message = "Purchase order not found." });

            if (!CanEdit(purchaseOrder.Status))
                return BadRequest(new { message = "Only draft or rejected purchase orders can be submitted for approval." });

            if (!purchaseOrder.PurchaseOrderLines.Any())
                return BadRequest(new { message = "A purchase order must contain at least one item before submission." });

            if (purchaseOrder.CreatedBy.HasValue && purchaseOrder.CreatedBy.Value != currentUserId && purchaseOrder.Status == "DRAFT")
                return Forbid();

            purchaseOrder.Status = "PENDING_APPROVAL";
            purchaseOrder.SubmittedAt = DateTime.UtcNow;
            purchaseOrder.ApprovedBy = null;
            purchaseOrder.ApprovedAt = null;
            purchaseOrder.RejectedBy = null;
            purchaseOrder.RejectedAt = null;
            purchaseOrder.RejectionReason = null;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order submitted for approval.",
                purchaseOrder.PurchaseOrderId,
                purchaseOrder.PoNumber,
                purchaseOrder.Status,
                purchaseOrder.SubmittedAt
            });
        }

        // POST: api/purchase-orders/{id}/approve
        [Authorize(Policy = "Permission:purchasing.approve")]
        [HttpPost("{id:long}/approve")]
        public async Task<IActionResult> Approve(long id)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
                return Unauthorized(new { message = "Authenticated user ID is missing." });

            var purchaseOrder = await _context.PurchaseOrders
                .Include(po => po.PurchaseOrderLines)
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
                return NotFound(new { message = "Purchase order not found." });

            if (purchaseOrder.Status != "PENDING_APPROVAL")
                return BadRequest(new { message = "Only purchase orders pending approval can be approved." });

            if (!purchaseOrder.CreatedBy.HasValue)
                return Conflict(new { message = "This purchase order has no recorded creator. Creator information must be corrected before approval." });

            if (purchaseOrder.CreatedBy.Value == currentUserId)
                return Forbid();

            if (!purchaseOrder.PurchaseOrderLines.Any())
                return BadRequest(new { message = "Purchase order must contain at least one item." });

            purchaseOrder.Status = "OPEN";
            purchaseOrder.ApprovedBy = currentUserId;
            purchaseOrder.ApprovedAt = DateTime.UtcNow;
            purchaseOrder.RejectedBy = null;
            purchaseOrder.RejectedAt = null;
            purchaseOrder.RejectionReason = null;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order approved and released for receiving.",
                purchaseOrder.PurchaseOrderId,
                purchaseOrder.PoNumber,
                purchaseOrder.Status,
                purchaseOrder.ApprovedBy,
                purchaseOrder.ApprovedAt
            });
        }

        // POST: api/purchase-orders/{id}/reject
        [Authorize(Policy = "Permission:purchasing.approve")]
        [HttpPost("{id:long}/reject")]
        public async Task<IActionResult> Reject(long id, [FromBody] RejectPurchaseOrderRequest request)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
                return Unauthorized(new { message = "Authenticated user ID is missing." });

            if (request == null || string.IsNullOrWhiteSpace(request.Reason))
                return BadRequest(new { message = "A rejection reason is required." });

            var purchaseOrder = await _context.PurchaseOrders
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

            if (purchaseOrder == null)
                return NotFound(new { message = "Purchase order not found." });

            if (purchaseOrder.Status != "PENDING_APPROVAL")
                return BadRequest(new { message = "Only purchase orders pending approval can be rejected." });

            if (!purchaseOrder.CreatedBy.HasValue)
                return Conflict(new { message = "This purchase order has no recorded creator. Creator information must be corrected before rejection." });

            if (purchaseOrder.CreatedBy.Value == currentUserId)
                return Forbid();

            purchaseOrder.Status = "REJECTED";
            purchaseOrder.RejectedBy = currentUserId;
            purchaseOrder.RejectedAt = DateTime.UtcNow;
            purchaseOrder.RejectionReason = request.Reason.Trim();
            purchaseOrder.ApprovedBy = null;
            purchaseOrder.ApprovedAt = null;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order rejected.",
                purchaseOrder.PurchaseOrderId,
                purchaseOrder.PoNumber,
                purchaseOrder.Status,
                purchaseOrder.RejectedBy,
                purchaseOrder.RejectedAt,
                purchaseOrder.RejectionReason
            });
        }

        public sealed class RejectPurchaseOrderRequest
        {
            public string Reason { get; set; } = string.Empty;
        }

    }
}
