
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using WMS.API.Data;
using WMS.API.DTOs.Users;
using WMS.API.Models;
using WMS.API.Services;

namespace WMS.API.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly WmsDbContext _context;
    private readonly PasswordService _passwordService;

    private static readonly string[] WarehouseScopedRoles =
    {
        "Warehouse Manager",
        "Warehouse Supervisor",
        "Warehouse Staff",
        "QC Inspector",
        "Picker / Packer",
        "Inventory Controller",
        "Auditor"
    };

    public UsersController(
        WmsDbContext context,
        PasswordService passwordService)
    {
        _context = context;
        _passwordService = passwordService;
    }

    private async Task<(AppUser? User, string? Error)> GetCurrentAdministrator()
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdClaim, out var userId))
            return (null, "Invalid authenticated user.");

        var user = await _context.AppUsers
            .Include(u => u.Roles)
            .Include(u => u.Warehouses)
            .FirstOrDefaultAsync(u =>
                u.UserId == userId && u.IsActive);

        if (user == null)
            return (null, "Authenticated user was not found or is inactive.");

        var isSuperAdmin = user.Roles.Any(r =>
            r.RoleName.Equals(
                "Super Admin",
                StringComparison.OrdinalIgnoreCase));

        var isSystemAdmin = user.Roles.Any(r =>
            r.RoleName.Equals(
                "System Admin",
                StringComparison.OrdinalIgnoreCase));

        if (!isSuperAdmin && !isSystemAdmin)
            return (null, "Only Super Admin or System Admin can create accounts.");

        return (user, null);
    }

    private static bool IsSuperAdmin(AppUser user)
    {
        return user.Roles.Any(r =>
            r.RoleName.Equals(
                "Super Admin",
                StringComparison.OrdinalIgnoreCase));
    }

    // Used by endpoints whose permission is granted to non-admin roles.
    private async Task<AppUser?> GetCurrentActiveUser()
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdClaim, out var userId))
            return null;

        return await _context.AppUsers
            .AsNoTracking()
            .Include(u => u.Roles)
            .Include(u => u.Warehouses)
            .FirstOrDefaultAsync(u =>
                u.UserId == userId && u.IsActive);
    }

    // Warehouse visibility is applied to non-Super-Admin users.
    private static bool SharesWarehouse(
        AppUser currentUser,
        AppUser targetUser)
    {
        if (IsSuperAdmin(currentUser))
            return true;

        var warehouseIds = currentUser.Warehouses
            .Select(w => w.WarehouseId)
            .ToHashSet();

        return targetUser.Warehouses.Any(w =>
            warehouseIds.Contains(w.WarehouseId));
    }

    // GET: api/users/assignable-roles
    // Returns only roles the current administrator may assign.
    [HttpGet("assignable-roles")]
    [Authorize(Policy = "Permission:users.invite")]
    public async Task<IActionResult> GetAssignableRoles()
    {
        var (administrator, error) =
            await GetCurrentAdministrator();

        if (administrator == null)
        {
            return Forbid();
        }

        var isSuperAdmin = IsSuperAdmin(administrator);

        var roles = await _context.Roles
            .AsNoTracking()
            .OrderBy(r => r.RoleName)
            .ToListAsync();

        var assignableRoles = roles
            .Where(role =>
            {
                var name = role.RoleName.Trim();

                if (name.Equals(
                    "Integration Service",
                    StringComparison.OrdinalIgnoreCase))
                    return false;

                if (name.Equals(
                    "Super Admin",
                    StringComparison.OrdinalIgnoreCase))
                    return isSuperAdmin;

                if (name.Equals(
                    "System Admin",
                    StringComparison.OrdinalIgnoreCase))
                    return isSuperAdmin;

                return true;
            })
            .Select(r => new
            {
                r.RoleId,
                r.RoleName,
                r.Description
            })
            .ToList();

        return Ok(assignableRoles);
    }

    // GET: api/users
    // Permission: users.view
    [HttpGet]
    [Authorize(Policy = "Permission:users.view")]
    public async Task<IActionResult> GetUsers()
    {
        var currentUser = await GetCurrentActiveUser();

        if (currentUser == null)
        {
            return Unauthorized(new
            {
                message = "User account not found or inactive."
            });
        }

        var usersQuery = _context.AppUsers
            .AsNoTracking()
            .AsQueryable();

        // Super Admin can view all users. Other permitted roles
        // are limited to users sharing at least one warehouse.
        if (!IsSuperAdmin(currentUser))
        {
            var warehouseIds = currentUser.Warehouses
                .Select(w => w.WarehouseId)
                .ToList();

            usersQuery = usersQuery.Where(u =>
                u.Warehouses.Any(w =>
                    warehouseIds.Contains(w.WarehouseId)));
        }

        var users = await usersQuery
            .OrderBy(u => u.FullName)
            .Select(u => new
            {
                u.UserId,
                u.EmployeeCode,
                u.FullName,
                u.Username,
                u.Email,
                u.IsActive,
                u.CreatedAt,

                Roles = u.Roles
                    .Select(r => new
                    {
                        r.RoleId,
                        r.RoleName
                    })
                    .ToList(),

                Warehouses = u.Warehouses
                    .Select(w => new
                    {
                        w.WarehouseId,
                        w.WarehouseCode,
                        w.WarehouseName
                    })
                    .ToList()
            })
            .ToListAsync();

        return Ok(users);
    }

    // PATCH: api/users/{id}/status
    // Activate or deactivate a user account.
    [HttpPatch("{id:long}/status")]
    [Authorize(Policy = "Permission:users.disable")]
    public async Task<IActionResult> ToggleUserStatus(long id)
    {
        var user = await _context.AppUsers
            .Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.UserId == id);

        if (user == null)
        {
            return NotFound(new
            {
                message = "User not found."
            });
        }

        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdClaim, out var currentUserId))
        {
            return Unauthorized();
        }

        // Prevent the currently logged-in user from
        // deactivating their own account.
        if (currentUserId == id)
        {
            return BadRequest(new
            {
                message = "You cannot deactivate your own account."
            });
        }

        user.IsActive = !user.IsActive;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            userId = user.UserId,
            fullName = user.FullName,
            isActive = user.IsActive,
            message = user.IsActive
                ? "User account activated successfully."
                : "User account deactivated successfully."
        });
    }

    // POST: api/users
    // Permission: users.invite
    [HttpPost]
    [Authorize(Policy = "Permission:users.invite")]
    public async Task<IActionResult> CreateUser(
        [FromBody] CreateUserDto request)
    {
        var (administrator, error) =
            await GetCurrentAdministrator();

        if (administrator == null)
        {
            return Forbid();
        }

        var isSuperAdmin = IsSuperAdmin(administrator);

        if (string.IsNullOrWhiteSpace(request.Username) ||
            string.IsNullOrWhiteSpace(request.FullName) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new
            {
                message = "Full name, username, and password are required."
            });
        }

        if (request.Password.Length < 8)
        {
            return BadRequest(new
            {
                message = "Password must contain at least 8 characters."
            });
        }

        if (request.RoleIds == null || request.RoleIds.Count == 0)
        {
            return BadRequest(new
            {
                message = "At least one role must be assigned."
            });
        }

        var username = request.Username.Trim();

        var usernameExists = await _context.AppUsers
            .AnyAsync(u =>
                u.Username.ToLower() == username.ToLower());

        if (usernameExists)
        {
            return Conflict(new
            {
                message = "Username already exists."
            });
        }

        if (!string.IsNullOrWhiteSpace(request.EmployeeCode))
        {
            var employeeCode = request.EmployeeCode.Trim();

            var employeeCodeExists = await _context.AppUsers
                .AnyAsync(u => u.EmployeeCode == employeeCode);

            if (employeeCodeExists)
            {
                return Conflict(new
                {
                    message = "Employee code already exists."
                });
            }
        }

        var requestedRoleIds = request.RoleIds
            .Distinct()
            .ToList();

        var roles = await _context.Roles
            .Where(r => requestedRoleIds.Contains(r.RoleId))
            .ToListAsync();

        if (roles.Count != requestedRoleIds.Count)
        {
            return BadRequest(new
            {
                message = "One or more role IDs are invalid."
            });
        }

        if (roles.Any(r => r.RoleName.Equals(
            "Integration Service",
            StringComparison.OrdinalIgnoreCase)))
        {
            return BadRequest(new
            {
                message = "Integration Service accounts must be provisioned separately."
            });
        }

        if (!isSuperAdmin &&
            roles.Any(r =>
                r.RoleName.Equals(
                    "Super Admin",
                    StringComparison.OrdinalIgnoreCase) ||
                r.RoleName.Equals(
                    "System Admin",
                    StringComparison.OrdinalIgnoreCase)))
        {
            return Forbid();
        }

        var hasGlobalAdminRole = roles.Any(r =>
            r.RoleName.Equals(
                "Super Admin",
                StringComparison.OrdinalIgnoreCase) ||
            r.RoleName.Equals(
                "System Admin",
                StringComparison.OrdinalIgnoreCase));

        if (hasGlobalAdminRole && roles.Count > 1)
        {
            return BadRequest(new
            {
                message = "Global administrator accounts must have only one administrator role."
            });
        }

        var warehouseIds = (request.WarehouseIds ?? new List<long>())
            .Distinct()
            .ToList();

        var requiresWarehouse = roles.Any(r =>
            WarehouseScopedRoles.Contains(
                r.RoleName,
                StringComparer.OrdinalIgnoreCase));

        if (requiresWarehouse && warehouseIds.Count == 0)
        {
            return BadRequest(new
            {
                message = "At least one warehouse must be assigned to this role."
            });
        }

        var warehouses = await _context.Warehouses
            .Where(w =>
                warehouseIds.Contains(w.WarehouseId) &&
                w.IsActive)
            .ToListAsync();

        if (warehouses.Count != warehouseIds.Count)
        {
            return BadRequest(new
            {
                message = "One or more warehouse IDs are invalid or inactive."
            });
        }

        // System Admin scope restriction.
        if (!isSuperAdmin)
        {
            var administratorWarehouseIds =
                administrator.Warehouses
                    .Select(w => w.WarehouseId)
                    .ToHashSet();

            var unauthorizedWarehouse = warehouseIds.Any(id =>
                !administratorWarehouseIds.Contains(id));

            if (unauthorizedWarehouse)
            {
                return Forbid();
            }
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            var newUser = new AppUser
            {
                EmployeeCode = request.EmployeeCode?.Trim(),
                FullName = request.FullName.Trim(),
                Username = username,
                Email = request.Email?.Trim(),
                PasswordHash = _passwordService.HashPassword(
                    request.Password),
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                Roles = roles,
                Warehouses = warehouses
            };

            _context.AppUsers.Add(newUser);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return StatusCode(201, new
            {
                message = "User account created successfully.",
                userId = newUser.UserId,
                employeeCode = newUser.EmployeeCode,
                fullName = newUser.FullName,
                username = newUser.Username,
                roles = roles.Select(r => r.RoleName),
                warehouseIds = warehouses.Select(w => w.WarehouseId)
            });
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    // GET: api/users/{id}
    // Permission: users.view
    [HttpGet("{id:long}")]
    [Authorize(Policy = "Permission:users.view")]
    public async Task<IActionResult> GetUser(long id)
    {
        var currentUser = await GetCurrentActiveUser();

        if (currentUser == null)
        {
            return Unauthorized(new
            {
                message = "User account not found or inactive."
            });
        }

        var targetUser = await _context.AppUsers
            .AsNoTracking()
            .Include(u => u.Roles)
            .Include(u => u.Warehouses)
            .FirstOrDefaultAsync(u => u.UserId == id);

        if (targetUser == null ||
            !SharesWarehouse(currentUser, targetUser))
        {
            return NotFound(new
            {
                message = "User not found."
            });
        }

        var user = new
        {
            targetUser.UserId,
            targetUser.EmployeeCode,
            targetUser.FullName,
            targetUser.Username,
            targetUser.Email,
            targetUser.IsActive,
            targetUser.CreatedAt,

            Roles = targetUser.Roles.Select(r => new
            {
                r.RoleId,
                r.RoleName
            }),

            Warehouses = targetUser.Warehouses.Select(w => new
            {
                w.WarehouseId,
                w.WarehouseCode,
                w.WarehouseName
            })
        };

        return Ok(user);
    }
}
