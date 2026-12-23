
using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.Models;

namespace WMS.API.Controllers
{
    [Route("api/purchase-order-reactivation")]
    [ApiController]
    public class PurchaseOrderReactivationController : ControllerBase
    {
        private readonly WmsDbContext _context;

        public PurchaseOrderReactivationController(WmsDbContext context)
        {
            _context = context;
        }

        private bool TryGetCurrentUserId(out long userId)
        {
            return long.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out userId);
        }

        // =====================================================
        // REQUEST PO REACTIVATION
        // POST: api/purchase-order-reactivation/purchase-orders/3/request
        // =====================================================

        [Authorize(Policy = "Permission:purchasing.manage")]
        [HttpPost("purchase-orders/{purchaseOrderId:long}/request")]
        public async Task<IActionResult> RequestReactivation(
            long purchaseOrderId,
            [FromBody] RequestReactivationDto request)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
                return Unauthorized(new
                {
                    message = "Authenticated user ID is missing."
                });

            if (request == null ||
                string.IsNullOrWhiteSpace(request.Reason))
            {
                return BadRequest(new
                {
                    message = "A reason for reusing the purchase order is required."
                });
            }

            var reason = request.Reason.Trim();

            if (reason.Length > 1000)
                return BadRequest(new
                {
                    message = "The reason cannot exceed 1000 characters."
                });

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var purchaseOrder = await _context.PurchaseOrders
                .Include(po => po.PurchaseOrderLines)
                .FirstOrDefaultAsync(po =>
                    po.PurchaseOrderId == purchaseOrderId);

            if (purchaseOrder == null)
                return NotFound(new
                {
                    message = "Purchase order not found."
                });

            if (purchaseOrder.Status != "CLOSED")
                return Conflict(new
                {
                    message = "Only closed purchase orders can be reactivated.",
                    purchaseOrder.PoNumber,
                    purchaseOrder.Status
                });

            if (!purchaseOrder.PurchaseOrderLines.Any())
                return Conflict(new
                {
                    message = "The purchase order has no lines to receive."
                });

            var pendingExists = await _context
                .PurchaseOrderReactivationRequests
                .AnyAsync(r =>
                    r.PurchaseOrderId == purchaseOrderId &&
                    r.Status == "PENDING");

            if (pendingExists)
                return Conflict(new
                {
                    message = "A reactivation request is already pending."
                });

            // Verify that every PO line was fully received
            // during the current receiving cycle.
            var lineIds = purchaseOrder.PurchaseOrderLines
                .Select(line => line.PoLineId)
                .ToList();

            var receivedQuantities = await _context.GoodsReceiptLines
                .Where(line =>
                    line.PoLineId.HasValue &&
                    lineIds.Contains(line.PoLineId.Value) &&
                    line.Receipt.PurchaseOrderId == purchaseOrderId &&
                    line.Receipt.ReceivingCycle == purchaseOrder.ReceivingCycle &&
                    line.Receipt.Status == "POSTED")
                .GroupBy(line => line.PoLineId)
                .Select(group => new
                {
                    PoLineId = group.Key,
                    ReceivedQuantity = group.Sum(
                        line => line.ReceivedQuantity)
                })
                .ToListAsync();

            var receivedLookup = receivedQuantities
                .ToDictionary(
                    x => x.PoLineId!.Value,
                    x => x.ReceivedQuantity);

            var incompleteLines = purchaseOrder.PurchaseOrderLines
                .Where(line =>
                    !receivedLookup.TryGetValue(
                        line.PoLineId, out var received) ||
                    received < line.OrderedQuantity)
                .Select(line => new
                {
                    line.PoLineId,
                    line.ItemId,
                    line.OrderedQuantity,
                    ReceivedQuantity =
                        receivedLookup.TryGetValue(
                            line.PoLineId, out var received)
                            ? received
                            : 0m
                })
                .ToList();

            if (incompleteLines.Any())
                return Conflict(new
                {
                    message =
                        "The purchase order cannot be reused because not all ordered quantities have been received.",
                    incompleteLines
                });

            var reactivationRequest =
                new PurchaseOrderReactivationRequest
                {
                    PurchaseOrderId = purchaseOrder.PurchaseOrderId,
                    FromCycle = purchaseOrder.ReceivingCycle,
                    ToCycle = purchaseOrder.ReceivingCycle + 1,
                    RequestedBy = currentUserId,
                    RequestedAt = DateTime.UtcNow,
                    Reason = reason,
                    Status = "PENDING"
                };

            _context.PurchaseOrderReactivationRequests.Add(
                reactivationRequest);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message =
                    "Purchase order reactivation request submitted successfully.",

                RequestId = reactivationRequest.RequestId,
                PurchaseOrderId = purchaseOrder.PurchaseOrderId,
                PoNumber = purchaseOrder.PoNumber,
                FromCycle = reactivationRequest.FromCycle,
                ToCycle = reactivationRequest.ToCycle,
                RequestedBy = reactivationRequest.RequestedBy,
                RequestedAt = reactivationRequest.RequestedAt,
                Reason = reactivationRequest.Reason,
                Status = reactivationRequest.Status
            });
        }

        // =====================================================
        // GET PENDING REACTIVATION REQUESTS
        // GET: api/purchase-order-reactivation/pending
        // =====================================================

        [Authorize(Policy = "Permission:purchasing.approve")]
        [HttpGet("pending")]
        public async Task<IActionResult> GetPendingRequests()
        {
            var requests = await _context
                .PurchaseOrderReactivationRequests
                .AsNoTracking()
                .Where(r => r.Status == "PENDING")
                .OrderBy(r => r.RequestedAt)
                .Select(r => new
                {
                    r.RequestId,
                    r.PurchaseOrderId,

                    PoNumber = r.PurchaseOrder.PoNumber,
                    PurchaseOrderStatus = r.PurchaseOrder.Status,

                    SupplierName =
                        r.PurchaseOrder.Supplier.SupplierName,

                    r.FromCycle,
                    r.ToCycle,

                    r.RequestedBy,
                    RequestedByName =
                        r.RequestedByNavigation.FullName,

                    r.RequestedAt,
                    r.Reason,
                    r.Status
                })
                .ToListAsync();

            return Ok(requests);
        }

        // =====================================================
        // APPROVE REACTIVATION REQUEST
        // POST: api/purchase-order-reactivation/requests/1/approve
        // =====================================================

        [Authorize(Policy = "Permission:purchasing.approve")]
        [HttpPost("requests/{requestId:long}/approve")]
        public async Task<IActionResult> ApproveRequest(
            long requestId,
            [FromBody] ReactivationDecisionDto? request)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
                return Unauthorized(new
                {
                    message = "Authenticated user ID is missing."
                });

            var remarks = request?.Remarks?.Trim();

            if (remarks?.Length > 1000)
                return BadRequest(new
                {
                    message = "Decision remarks cannot exceed 1000 characters."
                });

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var reactivationRequest = await _context
                .PurchaseOrderReactivationRequests
                .Include(r => r.PurchaseOrder)
                    .ThenInclude(po => po.PurchaseOrderLines)
                .FirstOrDefaultAsync(r =>
                    r.RequestId == requestId);

            if (reactivationRequest == null)
                return NotFound(new
                {
                    message = "Reactivation request not found."
                });

            if (reactivationRequest.Status != "PENDING")
                return Conflict(new
                {
                    message = "This request has already been processed.",
                    reactivationRequest.Status
                });

            if (reactivationRequest.RequestedBy == currentUserId)
                return Forbid();

            var purchaseOrder = reactivationRequest.PurchaseOrder;

            if (purchaseOrder.Status != "CLOSED")
                return Conflict(new
                {
                    message = "The purchase order is no longer closed.",
                    purchaseOrder.Status
                });

            if (purchaseOrder.ReceivingCycle !=
                reactivationRequest.FromCycle)
                return Conflict(new
                {
                    message =
                        "The purchase order receiving cycle has changed. This request is no longer valid."
                });

            if (purchaseOrder.PurchaseOrderLines.Count == 0)
                return Conflict(new
                {
                    message = "The purchase order has no lines."
                });

            // Recheck completion at approval time.
            var lineIds = purchaseOrder.PurchaseOrderLines
                .Select(line => line.PoLineId)
                .ToList();

            var receivedQuantities = await _context.GoodsReceiptLines
                .Where(line =>
                    line.PoLineId.HasValue &&
                    lineIds.Contains(line.PoLineId.Value) &&
                    line.Receipt.PurchaseOrderId ==
                        purchaseOrder.PurchaseOrderId &&
                    line.Receipt.ReceivingCycle ==
                        purchaseOrder.ReceivingCycle &&
                    line.Receipt.Status == "POSTED")
                .GroupBy(line => line.PoLineId)
                .Select(group => new
                {
                    PoLineId = group.Key,
                    ReceivedQuantity = group.Sum(
                        line => line.ReceivedQuantity)
                })
                .ToListAsync();

            var receivedLookup = receivedQuantities
                .ToDictionary(
                    x => x.PoLineId!.Value,
                    x => x.ReceivedQuantity);

            var incompleteLines = purchaseOrder.PurchaseOrderLines
                .Where(line =>
                    !receivedLookup.TryGetValue(
                        line.PoLineId, out var received) ||
                    received < line.OrderedQuantity)
                .Select(line => new
                {
                    line.PoLineId,
                    line.ItemId,
                    line.OrderedQuantity,
                    ReceivedQuantity =
                        receivedLookup.TryGetValue(
                            line.PoLineId, out var received)
                            ? received
                            : 0m
                })
                .ToList();

            if (incompleteLines.Any())
                return Conflict(new
                {
                    message =
                        "Reactivation denied because the previous receiving cycle is incomplete.",
                    incompleteLines
                });

            // Advance to the next receiving cycle.
            purchaseOrder.ReceivingCycle =
                reactivationRequest.ToCycle;

            purchaseOrder.Status = "OPEN";

            reactivationRequest.Status = "APPROVED";
            reactivationRequest.DecidedBy = currentUserId;
            reactivationRequest.DecidedAt = DateTime.UtcNow;
            reactivationRequest.DecisionRemarks = remarks;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message =
                    "Purchase order successfully reactivated.",

                RequestId = reactivationRequest.RequestId,
                PurchaseOrderId = purchaseOrder.PurchaseOrderId,
                PoNumber = purchaseOrder.PoNumber,

                PurchaseOrderStatus = purchaseOrder.Status,
                ReceivingCycle = purchaseOrder.ReceivingCycle,

                ReactivationRequestStatus =
                    reactivationRequest.Status,

                DecidedBy = reactivationRequest.DecidedBy,
                DecidedAt = reactivationRequest.DecidedAt,
                DecisionRemarks =
                    reactivationRequest.DecisionRemarks
            });
        }

        // =====================================================
        // REJECT REACTIVATION REQUEST
        // POST: api/purchase-order-reactivation/requests/1/reject
        // =====================================================

        [Authorize(Policy = "Permission:purchasing.approve")]
        [HttpPost("requests/{requestId:long}/reject")]
        public async Task<IActionResult> RejectRequest(
            long requestId,
            [FromBody] ReactivationDecisionDto? request)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
                return Unauthorized(new
                {
                    message = "Authenticated user ID is missing."
                });

            var remarks = request?.Remarks?.Trim();

            if (remarks?.Length > 1000)
                return BadRequest(new
                {
                    message = "Decision remarks cannot exceed 1000 characters."
                });

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var reactivationRequest = await _context
                .PurchaseOrderReactivationRequests
                .FirstOrDefaultAsync(r =>
                    r.RequestId == requestId);

            if (reactivationRequest == null)
                return NotFound(new
                {
                    message = "Reactivation request not found."
                });

            if (reactivationRequest.Status != "PENDING")
                return Conflict(new
                {
                    message = "This request has already been processed."
                });

            if (reactivationRequest.RequestedBy == currentUserId)
                return Forbid();

            reactivationRequest.Status = "REJECTED";
            reactivationRequest.DecidedBy = currentUserId;
            reactivationRequest.DecidedAt = DateTime.UtcNow;
            reactivationRequest.DecisionRemarks = remarks;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = "Purchase order reactivation request rejected.",

                RequestId = reactivationRequest.RequestId,
                PurchaseOrderId =
                    reactivationRequest.PurchaseOrderId,

                FromCycle = reactivationRequest.FromCycle,
                ToCycle = reactivationRequest.ToCycle,

                Status = reactivationRequest.Status,
                DecidedBy = reactivationRequest.DecidedBy,
                DecidedAt = reactivationRequest.DecidedAt,
                DecisionRemarks =
                    reactivationRequest.DecisionRemarks
            });
        }

        // =====================================================
        // GET REACTIVATION HISTORY
        // GET: api/purchase-order-reactivation/purchase-orders/3/history
        // =====================================================

        [Authorize(Policy = "Permission:purchasing.view")]
        [HttpGet("purchase-orders/{purchaseOrderId:long}/history")]
        public async Task<IActionResult> GetReactivationHistory(
            long purchaseOrderId)
        {
            var purchaseOrderExists = await _context.PurchaseOrders
                .AnyAsync(po =>
                    po.PurchaseOrderId == purchaseOrderId);

            if (!purchaseOrderExists)
                return NotFound(new
                {
                    message = "Purchase order not found."
                });

            var history = await _context
                .PurchaseOrderReactivationRequests
                .AsNoTracking()
                .Where(r =>
                    r.PurchaseOrderId == purchaseOrderId)
                .OrderByDescending(r => r.RequestedAt)
                .Select(r => new
                {
                    r.RequestId,
                    r.PurchaseOrderId,

                    r.FromCycle,
                    r.ToCycle,

                    r.RequestedBy,
                    RequestedByName =
                        r.RequestedByNavigation.FullName,

                    r.RequestedAt,
                    r.Reason,
                    r.Status,

                    r.DecidedBy,

                    DecidedByName =
                        r.DecidedByNavigation == null
                            ? null
                            : r.DecidedByNavigation.FullName,

                    r.DecidedAt,
                    r.DecisionRemarks
                })
                .ToListAsync();

            return Ok(history);
        }
    }

    // =====================================================
    // DTOs
    // =====================================================

    public class RequestReactivationDto
    {
        public string Reason { get; set; } = string.Empty;
    }

    public class ReactivationDecisionDto
    {
        public string? Remarks { get; set; }
    }
}
