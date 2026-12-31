// ============================================================
// MODULE : M14 — Administration
// LAYER  : Controller (MVC: C)
// FEATURE: F20 — Admin & AI Content Moderation
// SECURITY: two different gates on purpose.
//   * User management and platform stats are Admin only.
//   * The moderation queue also admits Moderator, so an administrator can
//     delegate content review without granting full platform control.
//   * Reporting content sits outside both — any signed-in user may report.
// ROUTES :
//   GET  /api/admin/stats                 platform statistics
//   GET  /api/admin/users?search=         user management
//   PUT  /api/admin/users/{id}/role       grant a role
//   DELETE /api/admin/users/{id}/sessions sign a user out everywhere
//   GET  /api/admin/reports?status=       moderation queue
//   PUT  /api/admin/reports/{id}/resolve  dismiss or remove
//   POST /api/admin/report                report content  (ANY user)
// ============================================================
using AiInnovationHub.Api.Models.DTOs;
using AiInnovationHub.Api.Security;
using AiInnovationHub.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AiInnovationHub.Api.Controllers;

[ApiController]
[Route("api/admin")]
// Each action names the permission it needs. Security/AccessControl.cs
// says which roles hold it.
[Authorize]
public class AdminController : BaseApiController
{
    private readonly IAdminService _admin;
    private readonly IModerationService _moderation;

    private readonly SessionManager _sessions;

    public AdminController(IAdminService admin, IModerationService moderation, SessionManager sessions)
    {
        _admin = admin; _moderation = moderation; _sessions = sessions;
    }

    // Signs a user out of every browser, for example after a lost laptop.
    [RequirePermission(Permission.RevokeSessions)]
    [HttpDelete("users/{id:guid}/sessions")]
    public async Task<IActionResult> EndSessions(Guid id, CancellationToken ct)
        => Ok(new { ended = await _sessions.RevokeAsync(s => s.UserId == id, ct) });

    [RequirePermission(Permission.ViewStatistics)]
    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken ct) => Ok(await _admin.StatsAsync(ct));

    [RequirePermission(Permission.ManageUsers)]
    [HttpGet("users")]
    public async Task<IActionResult> Users([FromQuery] string? search, CancellationToken ct)
        => Ok(await _admin.UsersAsync(search, ct));

    [RequirePermission(Permission.ManageUsers)]
    [HttpPut("users/{id:guid}/role")]
    public async Task<IActionResult> SetRole(Guid id, [FromBody] AdminRoleRequest req, CancellationToken ct)
    {
        var (ok, error) = await _admin.SetRoleAsync(id, UserId, req.Role, ct);
        if (!ok) return Fail(error);

        // New rights start with a new session.
        if (id != UserId) await _sessions.RevokeAsync(s => s.UserId == id, ct);
        return Ok(new { role = req.Role });
    }

    // Moderators hold this permission too.
    [RequirePermission(Permission.ModerateContent)]
    [HttpGet("reports")]
    public async Task<IActionResult> Reports([FromQuery] string? status, CancellationToken ct)
        => Ok(await _moderation.QueueAsync(status, ct));

    // action: "dismiss" keeps the content, "remove" deletes it
    [RequirePermission(Permission.ModerateContent)]
    [HttpPut("reports/{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, [FromQuery] string action, CancellationToken ct)
    {
        if (action is not ("dismiss" or "remove"))
            return Fail("Action must be 'dismiss' or 'remove'.");

        return await _moderation.ResolveAsync(id, UserId, action, ct)
            ? Ok(new { resolved = action })
            : Missing("That report does not exist.");
    }
}

// ---- Reporting is open to every signed-in user, not just admins ----
[ApiController]
[Route("api/moderation")]
[Authorize]
public class ModerationController : BaseApiController
{
    private readonly IModerationService _moderation;
    public ModerationController(IModerationService moderation) => _moderation = moderation;

    [HttpPost("report")]
    public async Task<IActionResult> Report([FromBody] ReportRequest req, CancellationToken ct)
    {
        var (ok, error) = await _moderation.ReportAsync(UserId, req, ct);
        return ok ? Ok(new { reported = true }) : Fail(error);
    }
}
