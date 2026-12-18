
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using WMS.API.Authorization;
using WMS.API.Data;
using WMS.API.Services;

var builder = WebApplication.CreateBuilder(args);

// =========================================
// CONTROLLERS
// =========================================

builder.Services.AddControllers();

// =========================================
// APPLICATION SERVICES
// =========================================

builder.Services.AddScoped<PasswordService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<InventoryPostingService>();
builder.Services.AddScoped<WarehouseProcessService>();

// =========================================
// POSTGRESQL DATABASE
// =========================================

builder.Services.AddDbContext<WmsDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// =========================================
// JWT CONFIGURATION
// =========================================

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("JWT Key is missing.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("JWT Issuer is missing.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("JWT Audience is missing.");

var keyBytes = Convert.FromBase64String(jwtKey);

if (keyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "JWT Key must contain at least 32 bytes.");
}

var signingKey = new SymmetricSecurityKey(keyBytes);

// =========================================
// CUSTOM PERMISSION AUTHORIZATION
// =========================================

builder.Services.AddSingleton<
    IAuthorizationPolicyProvider,
    PermissionPolicyProvider>();

builder.Services.AddScoped<
    IAuthorizationHandler,
    PermissionAuthorizationHandler>();

// =========================================
// AUTHENTICATION
// =========================================

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,

            ValidateAudience = true,
            ValidAudience = jwtAudience,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,

            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });

// =========================================
// AUTHORIZATION
// =========================================

builder.Services.AddAuthorization(options =>
{
    // All endpoints require an authenticated user
    // unless explicitly marked with [AllowAnonymous].
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// =========================================
// OPENAPI
// =========================================

builder.Services.AddOpenApi();

// =========================================
// APPLICATION PIPELINE
// =========================================

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Authentication must execute before authorization.
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
