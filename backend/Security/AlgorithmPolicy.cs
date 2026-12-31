// ============================================================
// MODULE : Security (CSE447) — REQUIREMENT 10
// PURPOSE: Decides which asymmetric algorithm protects which data.
//   RSA-2048 (OAEP)      user information, uploaded files
//   ECC P-256 (ElGamal)  posts and every text copied from a post
// This is the only place where that choice is made: KeyManager asks it
// what kind of key to create, and FieldCipher and FileVault encrypt
// through it. The two ciphers rest on different hard problems
// (factoring and elliptic-curve logarithms), so breaking one does not
// expose the data protected by the other.
// ============================================================
using System.Security.Cryptography;

namespace AiInnovationHub.Api.Security;

public sealed record AlgorithmRule(string Purpose, string Algorithm, string Protects);

public static class AlgorithmPolicy
{
    public const string Rsa = "RSA";
    public const string Ecc = "ECC";
    public const string Hmac = "HMAC";   // authenticates and fingerprints; never encrypts

    public static readonly IReadOnlyList<AlgorithmRule> Rules =
    [
        new(KeyPurpose.UserData,   Rsa,  "Names, e-mails, phone numbers and all profile text"),
        new(KeyPurpose.PostData,   Ecc,  "Ideas, posts, comments, projects, communities, challenges and messages"),
        new(KeyPurpose.FileData,   Rsa,  "The bytes of uploaded project files"),
        new(KeyPurpose.EmailIndex, Hmac, "Fingerprints used to look up an e-mail or a community name"),
        new(KeyPurpose.Integrity,  Hmac, "Tags that detect modified fields, rows and files"),
        new(KeyPurpose.Session,    Hmac, "Session tokens and CSRF tokens"),
    ];

    public static string For(string purpose) =>
        Rules.FirstOrDefault(r => r.Purpose == purpose)?.Algorithm
        ?? throw new KeyManagementException($"No algorithm is assigned to '{purpose}'.");

    // Purposes whose key encrypts data, as opposed to authenticating it.
    public static IEnumerable<AlgorithmRule> Encryption => Rules.Where(r => r.Algorithm != Hmac);

    // ---- DISPATCH ----
    public static byte[] Encrypt(byte[] data, ActiveKey key) => For(key.Purpose) switch
    {
        Rsa => RsaCipher.Encrypt(data, key.Rsa!.Public, key.Purpose),
        Ecc => EccCipher.Encrypt(data, key.Ecc!.Public),
        var other => throw new CryptographicException($"{other} is not an encryption algorithm."),
    };

    public static byte[] Decrypt(byte[] cipher, ActiveKey key) => For(key.Purpose) switch
    {
        Rsa => RsaCipher.Decrypt(cipher, key.Rsa!, key.Purpose),
        Ecc => EccCipher.Decrypt(cipher, key.Ecc!),
        var other => throw new CryptographicException($"{other} is not an encryption algorithm."),
    };

    // Called at startup, so an edit to the table above that drops back to
    // a single algorithm stops the server instead of passing unnoticed.
    public static void RequireTwoAlgorithms()
    {
        if (Encryption.Select(r => r.Algorithm).Distinct().Count() < 2)
            throw new KeyManagementException("At least two different asymmetric algorithms must be in use.");
    }
}
