// ============================================================
// MODULE : M1 — Authentication / Security (CSE447)
// LAYER  : Service
// PURPOSE: The second step of login.
//   Step 1  correct password      -> StartAsync returns a short-lived
//                                    challenge token, NOT a login token
//   Step 2  code from the phone   -> VerifyAsync returns the user, and
//                                    only then does a session start
// PROTECTION:
//   * a challenge expires after 5 minutes and works once
//   * 5 wrong codes lock the account's second step for 15 minutes
//   * a code that has been used cannot be used again
// ============================================================
using System.Security.Cryptography;
using System.Text;
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Models.DTOs;
using AiInnovationHub.Api.Models.Entities;
using AiInnovationHub.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace AiInnovationHub.Api.Services;

public interface ITwoFactorService
{
    Task<TwoFactorChallengeDto> StartAsync(User user, CancellationToken ct = default);
    Task<(User? user, string error)> VerifyAsync(string challengeToken, string code, CancellationToken ct = default);
}

public class TwoFactorService(AppDbContext db) : ITwoFactorService
{
    private const int MaxFailedCodes = 5;
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

    // `user` must be tracked by this DbContext and must already have proved
    // their password.
    public async Task<TwoFactorChallengeDto> StartAsync(User user, CancellationToken ct = default)
    {
        // Not set up yet (new account, or one from before 2FA existed):
        // give the user a new secret to scan.
        if (!user.TwoFactorEnabled) user.TotpSecret = Totp.NewSecret();

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.LoginChallenges.Add(new LoginChallenge
        {
            UserId = user.Id, TokenHash = HashToken(token), ExpiresAt = DateTime.UtcNow + ChallengeLifetime,
        });
        await db.SaveChangesAsync(ct);
        await db.LoginChallenges.Where(c => c.ExpiresAt < DateTime.UtcNow).ExecuteDeleteAsync(ct);

        return new TwoFactorChallengeDto
        {
            ChallengeToken = token,
            SetupRequired = !user.TwoFactorEnabled,
            // The secret is shown only during setup, never afterwards.
            Secret = user.TwoFactorEnabled ? null : user.TotpSecret,
            OtpAuthUri = user.TwoFactorEnabled ? null : Totp.SetupUri(user.TotpSecret!, user.Email),
        };
    }

    public async Task<(User? user, string error)> VerifyAsync(string challengeToken, string code,
                                                              CancellationToken ct = default)
    {
        var tokenHash = HashToken(challengeToken);
        var challenge = await db.LoginChallenges.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TokenHash == tokenHash && c.ExpiresAt > DateTime.UtcNow, ct);
        if (challenge is null) return (null, "This sign-in attempt has expired. Please enter your password again.");

        // ---- COUNT THE ATTEMPT BEFORE CHECKING IT ----
        // One atomic UPDATE, so parallel requests cannot get extra guesses.
        var now = DateTime.UtcNow;
        var account = db.Users.Where(u => u.Id == challenge.UserId);
        await account.Where(u => u.CodeLockedUntil != null && u.CodeLockedUntil <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CodeLockedUntil, (DateTime?)null)
                                      .SetProperty(u => u.FailedCodeCount, 0), ct);
        var allowed = await account.Where(u => u.FailedCodeCount < MaxFailedCodes)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.FailedCodeCount, u => u.FailedCodeCount + 1), ct);
        if (allowed == 0)
        {
            await LockIfExhaustedAsync();
            return (null, "Too many wrong codes. Please try again in 15 minutes.");
        }

        // ---- CHECK THE CODE ----
        var user = await account.FirstAsync(ct);
        var step = user.TotpSecret is null ? null : Totp.Verify(user.TotpSecret, code.Trim(), DateTimeOffset.UtcNow);

        // Accept only a time step newer than the last one used. Being a single
        // UPDATE, the same code cannot succeed twice even at the same instant.
        var accepted = step is not null && await account.Where(u => u.LastTotpStep < step)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastTotpStep, step.Value)
                                      .SetProperty(u => u.FailedCodeCount, 0), ct) == 1;
        if (!accepted)
        {
            await LockIfExhaustedAsync();
            return (null, "That code is not correct. Wait for a new code and try again.");
        }

        // ---- USE UP THE CHALLENGE ----
        var used = await db.LoginChallenges.Where(c => c.Id == challenge.Id).ExecuteDeleteAsync(ct);
        if (used != 1) return (null, "This sign-in attempt has already been used.");

        // Saved through EF, not ExecuteUpdate: this column is covered by the
        // row's integrity tag, which SaveChanges renews.
        user.TwoFactorEnabled = true;
        await db.SaveChangesAsync(ct);
        return (user, "");

        Task LockIfExhaustedAsync() => account
            .Where(u => u.FailedCodeCount >= MaxFailedCodes && u.CodeLockedUntil == null)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CodeLockedUntil, now + LockTime), ct);
    }

    private static string HashToken(string token) => Convert.ToHexString(Sha256.Hash(Encoding.UTF8.GetBytes(token)));
}
