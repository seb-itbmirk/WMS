
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using WMS.API.Data;
using WMS.API.DTOs;
using WMS.API.Models;

namespace WMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class WarehousesController : ControllerBase
{
    private readonly WmsDbContext _context;

    public WarehousesController(WmsDbContext context)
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

    private async Task<bool> HasWarehouseAccessAsync(
        long userId,
        long warehouseId)
    {
        if (await IsSuperAdminAsync(userId))
            return true;

        return await _context.AppUsers.AnyAsync(u =>
            u.UserId == userId &&
            u.IsActive &&
            u.Warehouses.Any(w =>
                w.WarehouseId == warehouseId));
    }

    private async Task<List<WarehouseProcessAssignment>?>
        BuildProcessAssignmentsAsync(List<long>? processIds)
    {
        var ids = (processIds ?? new List<long>())
            .Distinct()
            .ToList();

        if (ids.Any(id => id <= 0))
            return null;

        var processes = await _context.WarehouseProcesses
            .Where(p => ids.Contains(p.ProcessId) && p.IsActive)
            .ToListAsync();

        if (processes.Count != ids.Count)
            return null;

        return ids.Select(id => new WarehouseProcessAssignment
        {
            ProcessId = id
        }).ToList();
    }


    private static WarehouseResponseDto MapWarehouse(Warehouse warehouse)
    {
        return new WarehouseResponseDto
        {
            WarehouseId = warehouse.WarehouseId,
            WarehouseCode = warehouse.WarehouseCode,
            WarehouseName = warehouse.WarehouseName,
            City = warehouse.City,
            Address = warehouse.Address,
            IsActive = warehouse.IsActive,

            WarehouseProcessAssignments =
                warehouse.WarehouseProcessAssignments
                    .Select(a => new WarehouseProcessAssignmentResponseDto
                    {
                        WarehouseId = a.WarehouseId,
                        ProcessId = a.ProcessId,

                        Process = a.Process == null
                            ? null
                            : new WarehouseProcessResponseDto
                            {
                                ProcessId = a.Process.ProcessId,
                                ProcessCode = a.Process.ProcessCode,
                                ProcessName = a.Process.ProcessName,
                                Description = a.Process.Description
                            }
                    })
                    .ToList()
        };
    }

    // GET: api/warehouses/processes
    [HttpGet("processes")]
    [Authorize(Policy = "Permission:warehouses.view")]
    public async Task<IActionResult> GetWarehouseProcesses()
    {
        var processes = await _context.WarehouseProcesses
            .AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.ProcessName)
            .Select(p => new
            {
                p.ProcessId,
                p.ProcessCode,
                p.ProcessName,
                p.Description
            })
            .ToListAsync();

        return Ok(processes);
    }


    // GET: api/warehouses
    [HttpGet]
    [Authorize(Policy = "Permission:warehouses.view")]
    public async Task<IActionResult> GetWarehouses()
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        IQueryable<Warehouse> query;

        if (await IsSuperAdminAsync(userId))
        {
            query = _context.Warehouses;
        }
        else
        {
            query = _context.AppUsers
                .Where(u => u.UserId == userId)
                .SelectMany(u => u.Warehouses);
        }


        var warehouses = await query
            .AsNoTracking()
            .Include(w => w.WarehouseProcessAssignments)
                .ThenInclude(a => a.Process)
            .OrderBy(w => w.WarehouseCode)
            .ToListAsync();

        return Ok(warehouses.Select(MapWarehouse).ToList());

    }

    // GET: api/warehouses/1
    [HttpGet("{id:long}")]
    [Authorize(Policy = "Permission:warehouses.view")]
    public async Task<IActionResult> GetWarehouse(long id)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        if (!await HasWarehouseAccessAsync(userId, id))
        {
            return NotFound(new
            {
                message = "Warehouse not found."
            });
        }

        var warehouse = await _context.Warehouses
            .AsNoTracking()
            .Include(w => w.WarehouseProcessAssignments)
                .ThenInclude(a => a.Process)
            .FirstOrDefaultAsync(w => w.WarehouseId == id);

        if (warehouse == null)
        {
            return NotFound(new
            {
                message = "Warehouse not found."
            });
        }

        return Ok(MapWarehouse(warehouse));
    }

    // POST: api/warehouses
    [HttpPost]
    [Authorize(Policy = "Permission:warehouses.create")]
    public async Task<IActionResult> CreateWarehouse(
        [FromBody] CreateWarehouseDto dto)
    {
        if (dto == null)
        {
            return BadRequest(new
            {
                message = "Warehouse data is required."
            });
        }

        var warehouseCode = dto.WarehouseCode?.Trim();
        var warehouseName = dto.WarehouseName?.Trim();

        if (string.IsNullOrWhiteSpace(warehouseCode) ||
            string.IsNullOrWhiteSpace(warehouseName))
        {
            return BadRequest(new
            {
                message = "Warehouse code and warehouse name are required."
            });
        }

        if (warehouseCode.Length > 30 ||
            warehouseName.Length > 150)
        {
            return BadRequest(new
            {
                message = "Warehouse code must not exceed 30 characters and warehouse name must not exceed 150 characters."
            });
        }

        if (dto.City?.Length > 100)
        {
            return BadRequest(new
            {
                message = "City must not exceed 100 characters."
            });
        }

        var existingWarehouse = await _context.Warehouses
            .AnyAsync(w => w.WarehouseCode == warehouseCode);

        if (existingWarehouse)
        {
            return Conflict(new
            {
                message = "Warehouse code already exists."
            });
        }

        var assignments = await BuildProcessAssignmentsAsync(
            dto.ProcessIds);

        if (assignments == null)
        {
            return BadRequest(new
            {
                message = "One or more selected warehouse processes are invalid or inactive."
            });
        }

        var warehouse = new Warehouse
        {
            WarehouseCode = warehouseCode,
            WarehouseName = warehouseName,
            City = dto.City?.Trim(),
            Address = dto.Address?.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            WarehouseProcessAssignments = assignments
        };

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            _context.Warehouses.Add(warehouse);

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();

            return Conflict(new
            {
                message = "Unable to create warehouse. The warehouse code may already exist."
            });
        }
        var createdWarehouse = await _context.Warehouses
            .AsNoTracking()
            .Include(w => w.WarehouseProcessAssignments)
                .ThenInclude(a => a.Process)
            .FirstAsync(w => w.WarehouseId == warehouse.WarehouseId);

        return StatusCode(201, MapWarehouse(createdWarehouse));
    }

    // PUT: api/warehouses/1
    [HttpPut("{id:long}")]
    [Authorize(Policy = "Permission:warehouses.update")]
    public async Task<IActionResult> UpdateWarehouse(
        long id,
        [FromBody] UpdateWarehouseDto dto)
    {
        if (dto == null)
        {
            return BadRequest(new
            {
                message = "Warehouse data is required."
            });
        }

        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        if (!await HasWarehouseAccessAsync(userId, id))
        {
            return NotFound(new
            {
                message = "Warehouse not found."
            });
        }

        var warehouse = await _context.Warehouses
            .Include(w => w.WarehouseProcessAssignments)
            .FirstOrDefaultAsync(w => w.WarehouseId == id);

        if (warehouse == null)
        {
            return NotFound(new
            {
                message = "Warehouse not found."
            });
        }

        var warehouseName = dto.WarehouseName?.Trim();

        if (string.IsNullOrWhiteSpace(warehouseName))
        {
            return BadRequest(new
            {
                message = "Warehouse name is required."
            });
        }

        if (warehouseName.Length > 150)
        {
            return BadRequest(new
            {
                message = "Warehouse name must not exceed 150 characters."
            });
        }

        if (dto.City?.Length > 100)
        {
            return BadRequest(new
            {
                message = "City must not exceed 100 characters."
            });
        }

        var assignments = await BuildProcessAssignmentsAsync(
            dto.ProcessIds);

        if (assignments == null)
        {
            return BadRequest(new
            {
                message = "One or more selected warehouse processes are invalid or inactive."
            });
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            warehouse.WarehouseName = warehouseName;
            warehouse.City = dto.City?.Trim();
            warehouse.Address = dto.Address?.Trim();

            _context.WarehouseProcessAssignments.RemoveRange(
                warehouse.WarehouseProcessAssignments);

            warehouse.WarehouseProcessAssignments = assignments;

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();

            return Conflict(new
            {
                message = "Unable to update warehouse."
            });
        }
        var updatedWarehouse = await _context.Warehouses
            .AsNoTracking()
            .Include(w => w.WarehouseProcessAssignments)
                .ThenInclude(a => a.Process)
            .FirstAsync(w => w.WarehouseId == warehouse.WarehouseId);

        return Ok(MapWarehouse(updatedWarehouse));
    }

    // GET: api/warehouses/assignable
    [HttpGet("assignable")]
    [Authorize(Policy = "Permission:users.invite")]
    public async Task<IActionResult> GetAssignableWarehouses()
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        IQueryable<Warehouse> query;

        if (await IsSuperAdminAsync(userId))
        {
            query = _context.Warehouses;
        }
        else
        {
            query = _context.AppUsers
                .Where(u => u.UserId == userId)
                .SelectMany(u => u.Warehouses);
        }

        var warehouses = await query
            .AsNoTracking()
            .Where(w => w.IsActive)
            .OrderBy(w => w.WarehouseName)
            .Select(w => new
            {
                w.WarehouseId,
                w.WarehouseCode,
                w.WarehouseName,
                w.City,
                w.IsActive
            })
            .ToListAsync();

        return Ok(warehouses);
    }

    // PATCH: api/warehouses/1/deactivate
    [HttpPatch("{id:long}/deactivate")]
    [Authorize(Policy = "Permission:warehouses.deactivate")]
    public async Task<IActionResult> DeactivateWarehouse(long id)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        if (!await HasWarehouseAccessAsync(userId, id))
        {
            return NotFound(new
            {
                message = "Warehouse not found."
            });
        }

        var warehouse = await _context.Warehouses
            .FirstOrDefaultAsync(w => w.WarehouseId == id);

        if (warehouse == null)
        {
            return NotFound(new
            {
                message = "Warehouse not found."
            });
        }

        if (!warehouse.IsActive)
        {
            return Ok(new
            {
                message = "Warehouse is already deactivated."
            });
        }

        warehouse.IsActive = false;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Warehouse deactivated successfully."
        });
    }
}
