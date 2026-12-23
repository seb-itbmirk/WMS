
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

        public PurchaseOrderReactivationController(
            WmsDbContext context)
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
            {
                return Unauthorized(new
                {
                    message = "Authenticated user ID is missing."
                });
            }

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
            {
                return BadRequest(new
                {
                    message = "The reason cannot exceed 1000 characters."
                });
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var purchaseOrder = await _context.PurchaseOrders
                .FirstOrDefaultAsync(po =>
                    po.PurchaseOrderId == purchaseOrderId);

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    message = "Purchase order not found."
                });
            }

            if (purchaseOrder.Status != "CLOSED")
            {
                return Conflict(new
                {
                    message =
                        "Only fully received and closed purchase orders can be reactivated.",
                    purchaseOrder.PoNumber,
                    purchaseOrder.Status
                });
            }

            var pendingRequestExists =
                await _context.PurchaseOrderReactivationRequests
                    .AnyAsync(r =>
                        r.PurchaseOrderId == purchaseOrderId &&
                        r.Status == "PENDING");

            if (pendingRequestExists)
            {
                return Conflict(new
                {
                    message =
                        "A reactivation request is already pending for this purchase order."
                });
            }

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

                reactivationRequest.RequestId,
                reactivationRequest.PurchaseOrderId,
                purchaseOrder.PoNumber,
                reactivationRequest.FromCycle,
                reactivationRequest.ToCycle,
                reactivationRequest.RequestedBy,
                reactivationRequest.RequestedAt,
                reactivationRequest.Reason,
                reactivationRequest.Status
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
            {
                return Unauthorized(new
                {
                    message = "Authenticated user ID is missing."
                });
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var reactivationRequest =
                await _context.PurchaseOrderReactivationRequests
                    .Include(r => r.PurchaseOrder)
                    .FirstOrDefaultAsync(r =>
                        r.RequestId == requestId);

            if (reactivationRequest == null)
            {
                return NotFound(new
                {
                    message = "Reactivation request not found."
                });
            }

            if (reactivationRequest.Status != "PENDING")
            {
                return Conflict(new
                {
                    message =
                        "This reactivation request has already been processed.",
                    reactivationRequest.Status
                });
            }

            // Prevent the requester from approving their own request.
            if (reactivationRequest.RequestedBy == currentUserId)
            {
                return Forbid();
            }

            var purchaseOrder = reactivationRequest.PurchaseOrder;

            if (purchaseOrder.Status != "CLOSED")
            {
                return Conflict(new
                {
                    message =
                        "The purchase order is no longer closed. The request cannot be approved.",
                    purchaseOrder.Status
                });
            }

            if (purchaseOrder.ReceivingCycle !=
                reactivationRequest.FromCycle)
            {
                return Conflict(new
                {
                    message =
                        "The purchase order receiving cycle has changed. This request is no longer valid."
                });
            }

            // Start the next receiving cycle.
            purchaseOrder.ReceivingCycle =
                reactivationRequest.ToCycle;

            purchaseOrder.Status = "OPEN";

            // Record the reactivation decision separately.
            // Original PO approval information remains unchanged.
            reactivationRequest.Status = "APPROVED";
            reactivationRequest.DecidedBy = currentUserId;
            reactivationRequest.DecidedAt = DateTime.UtcNow;
            reactivationRequest.DecisionRemarks =
                string.IsNullOrWhiteSpace(request?.Remarks)
                    ? null
                    : request.Remarks.Trim();

            if (reactivationRequest.DecisionRemarks?.Length > 1000)
            {
                return BadRequest(new
                {
                    message =
                        "Decision remarks cannot exceed 1000 characters."
                });
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message =
                    "Purchase order reactivated successfully. It is now available for a new receiving cycle.",

                RequestId = reactivationRequest.RequestId,
                PurchaseOrderId = purchaseOrder.PurchaseOrderId,
                PoNumber = purchaseOrder.PoNumber,
                PurchaseOrderStatus = purchaseOrder.Status,
                ReceivingCycle = purchaseOrder.ReceivingCycle,

                ReactivationRequestStatus = reactivationRequest.Status,
                DecidedBy = reactivationRequest.DecidedBy,
                DecidedAt = reactivationRequest.DecidedAt,
                DecisionRemarks = reactivationRequest.DecisionRemarks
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
            {
                return Unauthorized(new
                {
                    message = "Authenticated user ID is missing."
                });
            }

            var reactivationRequest =
                await _context.PurchaseOrderReactivationRequests
                    .FirstOrDefaultAsync(r =>
                        r.RequestId == requestId);

            if (reactivationRequest == null)
            {
                return NotFound(new
                {
                    message = "Reactivation request not found."
                });
            }

            if (reactivationRequest.Status != "PENDING")
            {
                return Conflict(new
                {
                    message =
                        "This reactivation request has already been processed."
                });
            }

            if (reactivationRequest.RequestedBy == currentUserId)
            {
                return Forbid();
            }

            var remarks = request?.Remarks?.Trim();

            if (remarks?.Length > 1000)
            {
                return BadRequest(new
                {
                    message =
                        "Decision remarks cannot exceed 1000 characters."
                });
            }

            reactivationRequest.Status = "REJECTED";
            reactivationRequest.DecidedBy = currentUserId;
            reactivationRequest.DecidedAt = DateTime.UtcNow;
            reactivationRequest.DecisionRemarks = remarks;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Purchase order reactivation request rejected.",

                reactivationRequest.RequestId,
                reactivationRequest.PurchaseOrderId,
                reactivationRequest.FromCycle,
                reactivationRequest.ToCycle,
                reactivationRequest.Status,
                reactivationRequest.DecidedBy,
                reactivationRequest.DecidedAt,
                reactivationRequest.DecisionRemarks
            });
        }

        // =====================================================
        // GET REACTIVATION HISTORY FOR A PURCHASE ORDER
        // GET: api/purchase-order-reactivation/purchase-orders/3/history
        // =====================================================

        [Authorize(Policy = "Permission:purchasing.view")]
        [HttpGet("purchase-orders/{purchaseOrderId:long}/history")]
        public async Task<IActionResult> GetReactivationHistory(
            long purchaseOrderId)
        {
            var purchaseOrderExists =
                await _context.PurchaseOrders
                    .AnyAsync(po =>
                        po.PurchaseOrderId == purchaseOrderId);

            if (!purchaseOrderExists)
            {
                return NotFound(new
                {
                    message = "Purchase order not found."
                });
            }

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

    // =========================================================
    // REQUEST DTOs
    // =========================================================

    public class RequestReactivationDto
    {
        public string Reason { get; set; } = string.Empty;
    }

    public class ReactivationDecisionDto
    {
        public string? Remarks { get; set; }
    }
}