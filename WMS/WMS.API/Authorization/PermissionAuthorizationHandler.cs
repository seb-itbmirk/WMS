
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
        if (context.User.Identity?.IsAuthenticated != true)
            return;

        var userIdClaim = context.User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(userIdClaim, out var userId))
            return;

        try
        {
            var hasPermission = await _context.Database
                .SqlQuery<bool>($"""
                    SELECT EXISTS (
                        SELECT 1
                        FROM user_roles ur
                        INNER JOIN role_permissions rp
                            ON rp.role_id = ur.role_id
                        INNER JOIN permissions p
                            ON p.permission_id = rp.permission_id
                        INNER JOIN app_users au
                            ON au.user_id = ur.user_id
                        WHERE ur.user_id = {userId}
                            AND p.permission_code = {requirement.PermissionCode}
                            AND au.is_active = TRUE
                    ) AS "Value"
                    """)
                .SingleAsync();

            if (hasPermission)
            {
                context.Succeed(requirement);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Permission authorization check failed.");

            // Fail closed: do not grant access if the
            // permission check cannot be completed.
        }
    }
}
