// ============================================================
// MODULE : Security (CSE447) — REQUIREMENT 12
// PURPOSE: Creates, checks and ends login sessions.
//
//   Attack                        Protection
//   ----------------------------  ------------------------------------
//   Script steals the token       HttpOnly cookie: JavaScript cannot
//                                 read it, nothing is in localStorage
//   Token read on the network     Secure cookie, never in a URL
//   Token stolen from database    only its HMAC is stored
//   Session row edited            covered by an integrity tag
//   Session fixation              a new random token after every login;
//                                 a token from the browser is never adopted
//   Cookie copied elsewhere       bound to the browser's User-Agent; a
//                                 mismatch ends the session
//   Cross-site request (CSRF)     SameSite=Strict, plus a CSRF token on
//                                 every request that changes something
//   Forgotten session             ends after 20 idle minutes, and after
//                                 8 hours in any case
//   Lost device                   sessions can be listed and ended by the
//                                 user or by an administrator, at once
// ============================================================
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Models.DTOs;
using AiInnovationHub.Api.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AiInnovationHub.Api.Security;

public sealed record ActiveSession(Guid Id, Guid UserId, string Role, string CsrfToken);

public class SessionManager(AppDbContext db, KeyManager keys, IConfiguration config, ILogger<SessionManager> log)
{
    // "__Host-" makes browsers insist on Secure, Path=/ and no Domain.
    public const string CookieName = "__Host-ideavault";

    private TimeSpan IdleLimit => TimeSpan.FromMinutes(config.GetValue("Session:IdleMinutes", 20));
    private TimeSpan AbsoluteLimit => TimeSpan.FromMinutes(config.GetValue("Session:AbsoluteMinutes", 480));

    // ---- START: only called after BOTH login steps succeeded ----
    // Returns the CSRF token. The session token itself goes into the cookie
    // and never into a response body.
    public async Task<string> StartAsync(HttpContext http, User user, CancellationToken ct = default)
    {
        await EndAsync(http, ct);                // whatever this browser held before
        await RemoveExpiredAsync(ct);

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.UserSessions.Add(new UserSession
        {
            UserId = user.Id,
            TokenHash = Mac("token", token),
            UserAgentHash = Mac("browser", http.Request.Headers.UserAgent.ToString()),
            Device = DeviceName(http.Request.Headers.UserAgent.ToString()),
            ExpiresAt = DateTimeOffset.UtcNow.Add(AbsoluteLimit).ToUnixTimeSeconds(),
        });
        await db.SaveChangesAsync(ct);

        http.Response.Cookies.Append(CookieName, token, CookieSettings());
        return Mac("csrf", token);
    }

    // ---- CHECK: runs on every request ----
    public async Task<ActiveSession?> AuthenticateAsync(HttpContext http, CancellationToken ct = default)
    {
        if (!http.Request.Cookies.TryGetValue(CookieName, out var token) || token.Length != 64) return null;

        var hash = Mac("token", token);
        var session = await db.UserSessions.Where(s => s.TokenHash == hash)
            .Select(s => new { s.Id, s.UserId, s.UserAgentHash, s.ExpiresAt, s.LastSeenAt, s.User!.Role })
            .FirstOrDefaultAsync(ct);
        if (session is null) return null;

        // Was the session or the account's role edited in the database?
        db.Integrity.NoteRead(typeof(UserSession), session.Id);
        db.Integrity.NoteRead(typeof(User), session.UserId);
        await db.Integrity.VerifyReadsAsync(ct);

        var now = DateTimeOffset.UtcNow;
        if (now.ToUnixTimeSeconds() >= session.ExpiresAt || now.UtcDateTime - session.LastSeenAt > IdleLimit)
        {
            await RevokeAsync(s => s.Id == session.Id, ct);
            return null;
        }

        if (session.UserAgentHash != Mac("browser", http.Request.Headers.UserAgent.ToString()))
        {
            log.LogWarning("SESSION: {Id} was used from a different browser and has been ended.", session.Id);
            await RevokeAsync(s => s.Id == session.Id, ct);
            return null;
        }

        // Once a minute is precise enough and avoids a write per request.
        // The notification bell polls by itself, which is not user activity:
        // counting it would keep a forgotten open tab signed in for hours.
        bool isPolling = http.Request.Path.StartsWithSegments("/api/notifications/count");
        if (!isPolling && now.UtcDateTime - session.LastSeenAt > TimeSpan.FromMinutes(1))
            await db.UserSessions.Where(s => s.Id == session.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAt, now.UtcDateTime), ct);

        return new ActiveSession(session.Id, session.UserId, session.Role, Mac("csrf", token));
    }

    // ---- END ----
    public async Task EndAsync(HttpContext http, CancellationToken ct = default)
    {
        if (!http.Request.Cookies.TryGetValue(CookieName, out var token)) return;
        var hash = Mac("token", token);
        await RevokeAsync(s => s.TokenHash == hash, ct);
        http.Response.Cookies.Delete(CookieName, CookieSettings());
    }

    // The row is deleted, so the cookie is useless from the next request on.
    public Task<int> RevokeAsync(System.Linq.Expressions.Expression<Func<UserSession, bool>> which, CancellationToken ct = default) =>
        db.UserSessions.Where(which).ExecuteDeleteAsync(ct);

    public Task<List<UserSession>> ListAsync(Guid userId, CancellationToken ct = default)
    {
        var oldest = DateTime.UtcNow - IdleLimit;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.ExpiresAt > now && s.LastSeenAt > oldest)
            .OrderByDescending(s => s.LastSeenAt).ToListAsync(ct);
    }

    private Task RemoveExpiredAsync(CancellationToken ct)
    {
        var oldest = DateTime.UtcNow - IdleLimit;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return RevokeAsync(s => s.ExpiresAt <= now || s.LastSeenAt <= oldest, ct);
    }

    // ---- HELPERS ----
    // The label keeps the three uses apart, so a CSRF token can never be
    // mistaken for the stored form of a session token.
    private string Mac(string label, string value) =>
        Convert.ToHexString(Hmac.Sha256Mac(keys.Current(KeyPurpose.Session).Hmac!, Encoding.UTF8.GetBytes($"{label}|{value}")));

    private static CookieOptions CookieSettings() => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true,
    };

    // A readable name for the session list. Display only, never trusted.
    private static string DeviceName(string agent)
    {
        string browser = agent.Contains("Edg/") ? "Edge" : agent.Contains("Chrome/") ? "Chrome"
                       : agent.Contains("Firefox/") ? "Firefox" : agent.Contains("Safari/") ? "Safari" : "Unknown browser";
        string system = agent.Contains("iPhone") ? "iPhone" : agent.Contains("Android") ? "Android"
                      : agent.Contains("Mac OS") ? "macOS" : agent.Contains("Windows") ? "Windows"
                      : agent.Contains("Linux") ? "Linux" : "unknown system";
        return $"{browser} on {system}";
    }
}

// ============================================================
// CONNECTION TO ASP.NET
// ============================================================
public class SessionAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, SessionManager sessions) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Session";
    public const string SessionIdClaim = "session_id";
    public const string CsrfClaim = "csrf";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        ActiveSession? session;
        try { session = await sessions.AuthenticateAsync(Context, Context.RequestAborted); }
        catch (IntegrityException ex)
        {
            Logger.LogError("INTEGRITY: {Message} The session was refused.", ex.Message);
            return AuthenticateResult.Fail("Integrity check failed.");
        }
        if (session is null) return AuthenticateResult.NoResult();

        var identity = new ClaimsIdentity(
        [
            new(ClaimTypes.NameIdentifier, session.UserId.ToString()),
            new(ClaimTypes.Role, session.Role),
            new(SessionIdClaim, session.Id.ToString()),
            new(CsrfClaim, session.CsrfToken),
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Refuse(Context, StatusCodes.Status401Unauthorized, "Please sign in.");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        Refuse(Context, StatusCodes.Status403Forbidden, "Your role does not allow this.");

    public static Task Refuse(HttpContext context, int status, string message)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new ErrorResponse(message));
    }
}

// Another website can make a browser send a request, but it cannot read
// the CSRF token, so it cannot send the matching header.
public class CsrfMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-CSRF-Token";

    public Task InvokeAsync(HttpContext context)
    {
        bool changesSomething = !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)
                                  || HttpMethods.IsOptions(context.Request.Method));
        // Login and registration run without a session, so they have no token yet.
        bool isPublic = context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null;
        var expected = context.User.FindFirstValue(SessionAuthenticationHandler.CsrfClaim);

        if (changesSomething && !isPublic && expected is not null
            && !Hmac.AreEqual(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(context.Request.Headers[HeaderName].ToString())))
            return SessionAuthenticationHandler.Refuse(context, StatusCodes.Status403Forbidden,
                "This request could not be verified. Please reload the page and try again.");

        return next(context);
    }
}
