
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Controllers;

[ApiController]
[Route("api/inventory-transaction-worklist")]
[Authorize(Policy = "Permission:inventory.view")]
public class InventoryTransactionWorklistController : ControllerBase
{
    private readonly WmsDbContext _context;

    public InventoryTransactionWorklistController(WmsDbContext context)
    {
        _context = context;
    }

    // GET: api/inventory-transaction-worklist
    // GET: api/inventory-transaction-worklist?status=POSTED
    // GET: api/inventory-transaction-worklist?transactionType=RECEIPT
    // GET: api/inventory-transaction-worklist?warehouseId=1
    // GET: api/inventory-transaction-worklist?page=1&pageSize=20
    [HttpGet]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] string? transactionType = null,
        [FromQuery] long? warehouseId = null,
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdValue, out var userId))
            return Unauthorized();

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var currentUser = await _context.AppUsers
            .AsNoTracking()
            .Where(u => u.UserId == userId && u.IsActive)
            .Select(u => new
            {
                u.UserId,
                IsSuperAdmin = u.Roles.Any(r =>
                    r.RoleName == "Super Admin"),
                WarehouseIds = u.Warehouses
                    .Select(w => w.WarehouseId)
                    .ToList()
            })
            .FirstOrDefaultAsync();

        if (currentUser == null)
            return Unauthorized();

        if (!currentUser.IsSuperAdmin &&
            currentUser.WarehouseIds.Count == 0)
        {
            return Ok(new
            {
                Page = page,
                PageSize = pageSize,
                TotalRecords = 0,
                TotalPages = 0,
                Transactions = new List<object>()
            });
        }

        var query = _context.InventoryTransactions
            .AsNoTracking()
            .AsQueryable();

        // Restrict non-Super Admin users to transactions
        // involving their assigned warehouses.
        if (!currentUser.IsSuperAdmin)
        {
            query = query.Where(t =>
                t.InventoryTransactionLines.Any(line =>
                    (line.FromBin != null &&
                     currentUser.WarehouseIds.Contains(
                         line.FromBin.Zone.WarehouseId))
                    ||
                    (line.ToBin != null &&
                     currentUser.WarehouseIds.Contains(
                         line.ToBin.Zone.WarehouseId))));
        }

        // Optional warehouse filter.
        if (warehouseId.HasValue)
        {
            if (!currentUser.IsSuperAdmin &&
                !currentUser.WarehouseIds.Contains(warehouseId.Value))
            {
                return Forbid();
            }

            query = query.Where(t =>
                t.InventoryTransactionLines.Any(line =>
                    (line.FromBin != null &&
                     line.FromBin.Zone.WarehouseId == warehouseId.Value)
                    ||
                    (line.ToBin != null &&
                     line.ToBin.Zone.WarehouseId == warehouseId.Value)));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = status.Trim().ToUpper();

            query = query.Where(t =>
                t.Status.ToUpper() == normalizedStatus);
        }

        if (!string.IsNullOrWhiteSpace(transactionType))
        {
            var normalizedType = transactionType.Trim().ToUpper();

            query = query.Where(t =>
                t.TransactionType.ToUpper() == normalizedType);
        }

        if (dateFrom.HasValue)
        {
            query = query.Where(t =>
                t.TransactionDate >= dateFrom.Value);
        }

        if (dateTo.HasValue)
        {
            // Include the entire date supplied by the user.
            var exclusiveDateTo = dateTo.Value.Date.AddDays(1);

            query = query.Where(t =>
                t.TransactionDate < exclusiveDateTo);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchTerm = search.Trim().ToLower();

            query = query.Where(t =>
                t.TransactionNumber.ToLower().Contains(searchTerm) ||
                (t.ReferenceNumber != null &&
                 t.ReferenceNumber.ToLower().Contains(searchTerm)) ||
                (t.Remarks != null &&
                 t.Remarks.ToLower().Contains(searchTerm)));
        }

        var totalRecords = await query.CountAsync();

        var transactions = await query
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.TransactionId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new
            {
                t.TransactionId,
                t.TransactionNumber,
                t.TransactionType,
                t.TransactionDate,
                t.ReferenceNumber,
                t.Remarks,
                t.Status,
                t.CreatedBy,
                CreatedByName = t.CreatedByNavigation != null
                    ? t.CreatedByNavigation.FullName
                    : null,
                t.PostedBy,
                PostedByName = t.PostedByNavigation != null
                    ? t.PostedByNavigation.FullName
                    : null,
                t.PostedAt,
                LineCount = t.InventoryTransactionLines.Count(),
                TotalQuantity = t.InventoryTransactionLines
                    .Select(line => (decimal?)line.Quantity)
                    .Sum() ?? 0
            })
            .ToListAsync();

        var totalPages = (int)Math.Ceiling(
            totalRecords / (double)pageSize);

        return Ok(new
        {
            Page = page,
            PageSize = pageSize,
            TotalRecords = totalRecords,
            TotalPages = totalPages,
            Transactions = transactions
        });
    }
}
