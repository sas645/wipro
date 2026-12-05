using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace CourierTrack.Shared;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "couriertrack";
    public string Audience { get; set; } = "couriertrack-api";
    /// <summary>Signing key. In Azure this comes from Key Vault secret <c>Jwt--Key</c>, never from appsettings.</summary>
    public string Key { get; set; } = string.Empty;
    public int LifetimeMinutes { get; set; } = 60;
}

public static class ServiceDefaults
{
    /// <summary>
    /// M3: shared settings from Azure App Configuration (keys "CourierTrack:*", e.g. CourierTrack:Jwt:Issuer)
    /// and secrets from Key Vault, both through the app's managed identity. Each is skipped when not configured,
    /// so the service runs locally with appsettings only.
    /// </summary>
    public static WebApplicationBuilder AddKeyVaultIfConfigured(this WebApplicationBuilder builder)
    {
        var credential = new DefaultAzureCredential();
        if (builder.Configuration["AppConfig:Endpoint"] is { Length: > 0 } endpoint)
            builder.Configuration.AddAzureAppConfiguration(o => o
                .Connect(new Uri(endpoint), credential)
                .Select("CourierTrack:*")
                .TrimKeyPrefix("CourierTrack:"));
        if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } uri)
            builder.Configuration.AddAzureKeyVault(new Uri(uri), credential);
        return builder;
    }

    /// <summary>JWT bearer auth + role policies shared by every API.</summary>
    public static IServiceCollection AddCourierJwt(this IServiceCollection services, IConfiguration config)
    {
        var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
        if (jwt.Key.Length < 32) throw new InvalidOperationException("Jwt:Key must be at least 32 characters (set it in Key Vault or user-secrets).");
        services.AddSingleton(jwt);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    RoleClaimType = "role",
                    NameClaimType = "name"
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy("Customer", p => p.RequireRole(Roles.Customer, Roles.Admin))
            .AddPolicy("HubOps", p => p.RequireRole(Roles.HubStaff, Roles.Admin))
            .AddPolicy("Delivery", p => p.RequireRole(Roles.DeliveryAgent, Roles.Admin))
            .AddPolicy("Admin", p => p.RequireRole(Roles.Admin));
        return services;
    }

    public static string IssueToken(JwtOptions jwt, string userId, string name, string email, string role, string? hubId = null)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId),
            new("name", name),
            new(JwtRegisteredClaimNames.Email, email),
            new("role", role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        if (hubId is not null) claims.Add(new Claim("hub_id", hubId));

        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(jwt.Issuer, jwt.Audience, claims, expires: DateTime.UtcNow.AddMinutes(jwt.LifetimeMinutes), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>OWASP secure headers for JSON APIs.</summary>
    public static IApplicationBuilder UseSecureHeaders(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h.XFrameOptions = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
        h["Cache-Control"] = "no-store";
        h["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        h.Remove("Server");
        await next();
    });

    /// <summary>Guards /internal/* endpoints (event fan-out, Azure Functions) with a shared key from Key Vault.</summary>
    public static IApplicationBuilder UseInternalKeyGuard(this IApplicationBuilder app, IConfiguration config) => app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Path.StartsWithSegments("/internal"))
        {
            var expected = config[InternalKey.ConfigKey];
            if (string.IsNullOrEmpty(expected) || ctx.Request.Headers[InternalKey.Header] != expected)
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
        }
        await next();
    });

    public static string? UserId(this ClaimsPrincipal user) => user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
}
