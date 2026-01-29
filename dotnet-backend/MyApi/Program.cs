using System.Linq.Expressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------
// JWT Bearer Authentication
//
// This tells ASP.NET Core to look for an "Authorization: Bearer <token>"
// header on every request. It then validates the token by:
//   1. Fetching Keycloak's public keys from the well-known endpoint
//   2. Verifying the token's cryptographic signature
//   3. Checking the issuer and expiration
// ---------------------------------------------------------------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Keycloak's realm URL. ASP.NET Core will automatically fetch
        // signing keys from: {Authority}/.well-known/openid-configuration
        options.Authority = builder.Configuration["Keycloak:Authority"];

        // Only disable HTTPS for local development!
        options.RequireHttpsMetadata = false;

        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuers = new[] { builder.Configuration["Keycloak:Authority"] },
            // Keycloak tokens may not include an 'aud' claim by default
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
        };

        // ---------------------------------------------------------------
        // Map Keycloak's nested role structure to ASP.NET's flat role claims.
        //
        // Keycloak token:  { "realm_access": { "roles": ["admin", "developer"] } }
        // ASP.NET expects: Claim(ClaimTypes.Role, "admin"), Claim(ClaimTypes.Role, "developer")
        //
        // This mapping enables [Authorize(Roles = "admin")] to work correctly.
        // ---------------------------------------------------------------
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                var claims = context.Principal!.Identities.First().Claims.ToList();

                var realmAccessClaim = claims.FirstOrDefault(c => c.Type == "realm_access");
                if (realmAccessClaim != null)
                {
                    var realmRoles = System.Text.Json.JsonSerializer
                        .Deserialize<Dictionary<string, List<string>>>(realmAccessClaim.Value);

                    if (realmRoles != null && realmRoles.ContainsKey("roles"))
                    {
                        foreach (var role in realmRoles["roles"])
                        {
                            claims.Add(new System.Security.Claims.Claim(
                                System.Security.Claims.ClaimTypes.Role, role));
                        }
                    }
                }

                context.Principal = new System.Security.Claims.ClaimsPrincipal(
                    new System.Security.Claims.ClaimsIdentity(claims, "Bearer"));

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// Allow Angular (running on different ports during development) to call this API
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngular", policy =>
    {
        policy
            .WithOrigins("http://localhost", "http://localhost:4200")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddControllers();

var app = builder.Build();

app.UseCors("AllowAngular");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();