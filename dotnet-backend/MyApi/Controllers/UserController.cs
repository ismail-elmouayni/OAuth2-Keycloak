using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

namespace MyApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]   // Every endpoint in this controller requires a valid Bearer token
public class UserController : ControllerBase
{
    /// <summary>
    /// Returns the authenticated user's profile.
    /// Extracts name, email, roles, and groups from the JWT token claims.
    /// </summary>
    [HttpGet("profile")]
    public ActionResult<UserProfileResponse> GetProfile()
    {
        var claims = HttpContext.User.Claims;

        // Keycloak sets "name" as the full name claim
        var name = claims.FirstOrDefault(c => c.Type == "name")?.Value
                ?? claims.FirstOrDefault(c => c.Type == ClaimTypes.Name)?.Value
                ?? "Unknown";

        var email = claims.FirstOrDefault(c => c.Type == ClaimTypes.Email)?.Value
                 ?? "Not provided";

        var roles = ExtractRealmRoles(claims);
        var groups = claims.Where(c => c.Type == "groups").Select(c => c.Value).ToList();
        var organization = claims.FirstOrDefault(c => c.Type == "organization")?.Value;

        return new UserProfileResponse(
            Name: name,
            Email: email,
            Roles: roles,
            Groups: groups,
            Organization: organization
        );
    }

    /// <summary>
    /// Admin-only endpoint. Demonstrates role-based authorization.
    /// Only users with the "admin" role can access this.
    /// </summary>
    [HttpGet("admin-data")]
    [Authorize(Roles = "admin")]
    public ActionResult<MessageResponse> GetAdminData()
    {
        var userName = HttpContext.User.Claims
            .FirstOrDefault(c => c.Type == "name")?.Value ?? "Admin";

        return new MessageResponse(
            Message: $"Welcome, {userName}! This endpoint is restricted to administrators only. " +
                     $"Your token has been validated through OAuth2-Proxy and ASP.NET Core."
        );
    }

    /// <summary>
    /// Returns all claims in the current token. Useful for debugging.
    /// </summary>
    [HttpGet("claims")]
    public ActionResult<ClaimsResponse> GetAllClaims()
    {
        var claims = HttpContext.User.Claims
            .Select(c => new ClaimDetail(Type: c.Type, Value: c.Value))
            .ToList();

        return new ClaimsResponse(Claims: claims);
    }

    // --- Helper: Extract roles from Keycloak's nested realm_access claim ---
    private static List<string> ExtractRealmRoles(IEnumerable<Claim> claims)
    {
        var roles = new List<string>();

        var realmAccessClaim = claims.FirstOrDefault(c => c.Type == "realm_access");
        if (realmAccessClaim == null) return roles;

        try
        {
            var realmAccess = JsonSerializer
                .Deserialize<Dictionary<string, List<string>>>(realmAccessClaim.Value);

            if (realmAccess != null && realmAccess.ContainsKey("roles"))
            {
                roles.AddRange(realmAccess["roles"]);
            }
        }
        catch (JsonException)
        {
            // Gracefully handle malformed realm_access claim
        }

        return roles;
    }
}

// --- Response Models ---

public record UserProfileResponse(
    string Name,
    string Email,
    List<string> Roles,
    List<string> Groups,
    string? Organization
);

public record MessageResponse(string Message);

public record ClaimsResponse(List<ClaimDetail> Claims);

public record ClaimDetail(string Type, string Value);