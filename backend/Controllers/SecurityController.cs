// ============================================================
// MODULE : Security (CSE447)
// LAYER  : Controller (MVC: C) — administrators only
// ROUTES :
//   GET  /api/security/overview        algorithms, protected data, roles
//   POST /api/security/integrity-scan  verify every row and file
// ============================================================
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace AiInnovationHub.Api.Controllers;

[ApiController]
[Route("api/security")]
[RequirePermission(Permission.CheckIntegrity)]
public class SecurityController(AppDbContext db, FieldCipher cipher, FileVault files) : BaseApiController
{
    [HttpGet("overview")]
    public IActionResult Overview() => Ok(new
    {
        algorithms = AlgorithmPolicy.Rules,
        tables = CriticalData.Catalogue.Select(e => new
        {
            name = e.Name, algorithm = AlgorithmPolicy.For(e.Purpose), encrypted = e.Encrypted, @sealed = e.Sealed,
        }),
        roles = AccessControl.Describe(),
    });

    [HttpPost("integrity-scan")]
    public async Task<IActionResult> Scan(CancellationToken ct)
    {
        var (rows, problems) = await db.Integrity.ScanAsync(cipher, ct);
        var (count, damaged) = await files.ScanAsync(ct);
        return Ok(new
        {
            rows, files = count,
            problems = problems.Select(p => new { table = p.Entity, id = p.Id.ToString(), detail = p.Detail })
                .Concat(damaged.Select(f => new { table = "Uploaded file", id = f, detail = "The file on disk was changed" })),
        });
    }
}
