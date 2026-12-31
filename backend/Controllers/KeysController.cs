// ============================================================
// MODULE : Security (CSE447) — Key Management
// LAYER  : Controller (MVC: C)
// ROUTES :
//   GET  /api/keys/public            current PUBLIC keys (any signed-in user)
//   GET  /api/keys                   key versions and status     (Admin)
//   POST /api/keys/{purpose}/rotate  new version + re-encrypt    (Admin)
// SECURITY: no route ever returns a private key, wrapped or not.
// ============================================================
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AiInnovationHub.Api.Controllers;

[ApiController]
[Route("api/keys")]
[Authorize]
public class KeysController(AppDbContext db, KeyManager keys, EncryptedDataMaintenance maintenance) : BaseApiController
{
    [HttpGet("public")]
    public async Task<IActionResult> PublicKeys(CancellationToken ct) =>
        Ok(await db.CryptoKeys.AsNoTracking()
            .Where(k => k.Status == "Active" && k.PublicKey != "")
            .OrderBy(k => k.Purpose)
            .Select(k => new { k.Purpose, k.Algorithm, k.Version, k.PublicKey }).ToListAsync(ct));

    [RequirePermission(Permission.ManageKeys)]
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await db.CryptoKeys.AsNoTracking()
            .OrderBy(k => k.Purpose).ThenByDescending(k => k.Version)
            .Select(k => new { k.Purpose, k.Algorithm, k.Version, k.Status, k.CreatedAt, k.RetiredAt }).ToListAsync(ct));

    [RequirePermission(Permission.ManageKeys)]
    [HttpPost("{purpose}/rotate")]
    public async Task<IActionResult> Rotate(string purpose)
    {
        if (AlgorithmPolicy.Encryption.All(r => r.Purpose != purpose))
            return Fail("Only encryption keys can be rotated.");

        // No cancellation token: closing the browser must not stop the
        // re-encryption halfway.
        var version = await keys.CreateNextVersionAsync(purpose);
        var updated = await maintenance.BringUpToDateAsync();
        return Ok(new { purpose, version, updated });
    }
}
