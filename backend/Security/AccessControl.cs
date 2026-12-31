// ============================================================
// MODULE : Security (CSE447) — REQUIREMENT 11
// PURPOSE: Role-based access control. One table says what each role may
//          do beyond the ordinary features every signed-in user has.
//   Regular users  use the platform and manage their OWN content
//   Administrators also manage users, keys, sessions and data integrity
//   Moderator, Judge and Organization each hold one extra permission,
//   so review or judging can be delegated without full control
// DENY BY DEFAULT
//   * an endpoint without [AllowAnonymous] requires a session
//   * an unknown role, or a role missing from the table, has no permission
// The role is read from the database on every request (SessionManager)
// and is covered by the row's integrity tag, so it cannot be forged.
// Ownership ("only the author may edit") is checked in the services.
// ============================================================
using Microsoft.AspNetCore.Authorization;

namespace AiInnovationHub.Api.Security;

public enum Permission
{
    ManageUsers, RevokeSessions, ManageKeys, CheckIntegrity, ViewStatistics,
    ModerateContent, CreateChallenges, JudgeChallenges,
}

public static class AccessControl
{
    public const string Admin = "Admin";

    // Roles a visitor may choose at sign-up. The others are granted by an
    // administrator. NOTE: keep in sync with frontend/src/constants/roles.js
    public static readonly string[] SelfServiceRoles =
        ["Innovator", "Researcher", "Entrepreneur", "Mentor", "Investor", "Organization"];

    public static readonly string[] AllRoles = [.. SelfServiceRoles, "Judge", "Moderator", Admin];

    private static readonly Dictionary<string, Permission[]> Granted = new(StringComparer.Ordinal)
    {
        [Admin]          = Enum.GetValues<Permission>(),
        ["Moderator"]    = [Permission.ModerateContent],
        ["Organization"] = [Permission.CreateChallenges],
        ["Judge"]        = [Permission.JudgeChallenges],
        // Innovator, Researcher, Entrepreneur, Mentor, Investor: none.
    };

    public static bool Can(string? role, Permission permission) =>
        role is not null && Granted.TryGetValue(role, out var permissions) && permissions.Contains(permission);

    public static object Describe() =>
        AllRoles.Select(r => new { role = r, permissions = (Granted.GetValueOrDefault(r) ?? []).Select(p => p.ToString()) });

    // ---- CONNECT THE TABLE TO ASP.NET ----
    public static string PolicyName(Permission permission) => $"permission:{permission}";

    public static IServiceCollection AddAccessControl(this IServiceCollection services) =>
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            foreach (var permission in Enum.GetValues<Permission>())
                options.AddPolicy(PolicyName(permission), policy => policy
                    .RequireAuthenticatedUser()
                    .RequireAssertion(context => Can(context.User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value, permission)));
        });
}

// Usage: [RequirePermission(Permission.ManageKeys)]
public class RequirePermissionAttribute(Permission permission) : AuthorizeAttribute(AccessControl.PolicyName(permission));
