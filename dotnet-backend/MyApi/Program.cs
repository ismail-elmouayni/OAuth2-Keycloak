using System.Linq.Expressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------
// JWT Bearer Authentication
//
// Challenge: Keycloak advertises "localhost:8080" as its issuer (for browser access),
// but this backend runs inside Docker and must reach Keycloak via "keycloak:8080".
//
// Solution: Manually configure the OIDC metadata retrieval to use the internal
// Docker hostname, while still accepting tokens with the localhost issuer.
// ---------------------------------------------------------------

// Internal URL for fetching OIDC config (reachable from inside Docker)
var keycloakInternalAuthority = builder.Configuration["Keycloak:Authority"]
    ?? "http://keycloak:8080/realms/tutorial-realm";

// External issuer URL that appears in tokens (what the browser sees)
const string keycloakExternalIssuer = "http://localhost:8080/realms/tutorial-realm";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Don't set Authority - we'll configure metadata manually
        options.RequireHttpsMetadata = false;

        // Explicitly set the metadata address to the internal Docker URL
        options.MetadataAddress = $"{keycloakInternalAuthority}/.well-known/openid-configuration";

        // Use a custom backchannel handler that rewrites localhost URLs to internal Docker URLs
        options.BackchannelHttpHandler = new RewriteJwksHandler(keycloakInternalAuthority);

        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            // Accept tokens from the external issuer (localhost) that browsers see
            ValidIssuers = new[] { keycloakExternalIssuer, keycloakInternalAuthority },
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
        };

        // ---------------------------------------------------------------
        // Map Keycloak's nested role structure to ASP.NET's flat role claims.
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

// ---------------------------------------------------------------
// Custom HTTP handler that rewrites localhost URLs to internal Docker URLs
// when fetching JWKS (signing keys) from Keycloak.
// ---------------------------------------------------------------
public class RewriteJwksHandler : HttpClientHandler
{
    private readonly string _internalAuthority;

    public RewriteJwksHandler(string internalAuthority)
    {
        _internalAuthority = internalAuthority;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Rewrite localhost URLs to internal Docker URLs
        if (request.RequestUri != null &&
            request.RequestUri.Host == "localhost" &&
            request.RequestUri.Port == 8080)
        {
            var internalUri = new Uri(_internalAuthority);
            var newUri = new UriBuilder(request.RequestUri)
            {
                Host = internalUri.Host,
                Port = internalUri.Port
            }.Uri;
            request.RequestUri = newUri;
        }

        return base.SendAsync(request, cancellationToken);
    }
}
