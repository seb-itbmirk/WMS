
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using WMS.API.Data;

namespace WMS.API.Authorization;

public class PermissionAuthorizationHandler
    : AuthorizationHandler<PermissionRequirement>
{
    private readonly WmsDbContext _context;
    private readonly ILogger<PermissionAuthorizationHandler> _logger;

    public PermissionAuthorizationHandler(
        WmsDbContext context,
        ILogger<PermissionAuthorizationHandler> logger)
    {
        _context = context;
        _logger = logger;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        // Authentication is required before checking permissions.
        if (context.User.Identity?.IsAuthenticated != true)
            return;

        // Extract authenticated user ID.
        var userIdClaim = context.User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdClaim, out var userId))
            return;

        try
        {
            // Verify that the user:
            // 1. Exists and is active.
            // 2. Has a role assigned.
            // 3. Has the requested permission through that role.

            var hasPermission = await _context.Database
                .SqlQuery<bool>($"""
                    SELECT EXISTS (
                        SELECT 1
                        FROM app_users au
                        INNER JOIN user_roles ur
                            ON ur.user_id = au.user_id
                        INNER JOIN role_permissions rp
                            ON rp.role_id = ur.role_id
                        INNER JOIN permissions p
                            ON p.permission_id = rp.permission_id
                        WHERE au.user_id = {userId}
                            AND au.is_active = TRUE
                            AND p.permission_code =
                                {requirement.PermissionCode}
                    ) AS "Value"
                    """)
                .SingleAsync();

            if (hasPermission)
            {
                context.Succeed(requirement);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Fail closed if permission verification fails.
            // Never grant access because of a database error.
            _logger.LogError(
                ex,
                "Permission verification failed for user {UserId} and permission {PermissionCode}.",
                userId,
                requirement.PermissionCode);
        }
    }
}
