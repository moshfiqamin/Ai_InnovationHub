// ============================================================
// MODULE : M1 — Authentication
// LAYER  : Service (business logic supporting the Controller)
// PURPOSE: Hash and verify passwords using PBKDF2.
// WHY HAND-WRITTEN: CSE447 asks for from-scratch implementations.
//   PBKDF2, HMAC and SHA-256 are our own code in Security/Hashing.cs.
//   The output is standard, so passwords hashed earlier still work.
// SECURITY: Random 128-bit salt per user, 100,000 iterations,
//   SHA-256, and a constant-time comparison to resist timing attacks.
// ============================================================
using System.Security.Cryptography;
using System.Text;
using AiInnovationHub.Api.Security;

namespace AiInnovationHub.Api.Services;

public static class PasswordHasher
{
    private const int SaltSize = 16;        // 128-bit salt
    private const int Iterations = 100_000; // deliberate slowdown vs brute force

    // ---- CREATE ----
    // Returns a fresh salt and the hash derived from password + salt.
    public static (string hash, string salt) HashPassword(string password)
    {
        byte[] saltBytes = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hashBytes = Pbkdf2.Derive(Encoding.UTF8.GetBytes(password), saltBytes, Iterations);

        return (Convert.ToBase64String(hashBytes), Convert.ToBase64String(saltBytes));
    }

    // ---- VERIFY ----
    // Re-derives the hash from the supplied password using the stored
    // salt, then compares. Returns false on any malformed stored value.
    public static bool VerifyPassword(string password, string storedHash, string storedSalt)
    {
        try
        {
            byte[] saltBytes = Convert.FromBase64String(storedSalt);
            byte[] expected = Convert.FromBase64String(storedHash);

            byte[] actual = Pbkdf2.Derive(Encoding.UTF8.GetBytes(password), saltBytes, Iterations);

            // Constant-time comparison: never leaks how much of the hash matched.
            return Hmac.AreEqual(actual, expected);
        }
        catch
        {
            return false;
        }
    }
}
