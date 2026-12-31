// ============================================================
// MODULE : Security (CSE447)
// LAYER  : Model (MVC: M)
// ============================================================
namespace AiInnovationHub.Api.Models.Entities;

// ---- KEY MANAGEMENT: one row per key version ----
public class CryptoKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Purpose { get; set; } = string.Empty;     // see KeyPurpose
    public string Algorithm { get; set; } = string.Empty;   // RSA | ECC | HMAC
    public int Version { get; set; }

    public string PublicKey { get; set; } = string.Empty;   // empty for HMAC

    // Never plaintext: encrypted with the RSA master key, whose private
    // half lives in a file outside the database.
    public string WrappedPrivateKey { get; set; } = string.Empty;

    // Active  = encrypts new data. Retired = kept only to decrypt.
    public string Status { get; set; } = "Active";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RetiredAt { get; set; }
}

// ---- TWO-STEP LOGIN: "password was correct, waiting for the code" ----
public class LoginChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TokenHash { get; set; } = string.Empty;   // the token itself is never stored
    public DateTime ExpiresAt { get; set; }

    public Guid UserId { get; set; }
    public User? User { get; set; }
}

// ---- LOGIN SESSION: one row per signed-in browser ----
public class UserSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TokenHash { get; set; } = string.Empty;       // HMAC; the token exists only in the cookie
    public string UserAgentHash { get; set; } = string.Empty;   // the browser this session belongs to
    public string Device { get; set; } = string.Empty;          // "Chrome on macOS", encrypted
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow; // for the idle limit
    public long ExpiresAt { get; set; }                         // Unix seconds; covered by the integrity tag

    public Guid UserId { get; set; }
    public User? User { get; set; }
}
