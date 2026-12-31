// ============================================================
// MODULE : Security (CSE447) — REQUIREMENT 9
// PURPOSE: Guarantees that only asymmetric encryption is used, and that
//          no built-in cipher, hash or signature is called.
// HOW    : at startup it reads the compiled application and lists every
//   type the code refers to. From System.Security.Cryptography only the
//   random number generator and one exception type are allowed. Calling
//   Aes, RSA, SHA256, HMACSHA256 or a crypto package anywhere in this
//   project makes the server refuse to start.
// SCOPE  : our own code. The framework's internals (for example TLS in
//   the web server) are outside the application and are not inspected.
// ============================================================
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace AiInnovationHub.Api.Security;

public class ForbiddenCryptographyException(string message) : Exception(message);

public static class AsymmetricOnlyPolicy
{
    private static readonly string[] Asymmetric = [AlgorithmPolicy.Rsa, AlgorithmPolicy.Ecc];

    // The .NET types our own algorithms are built on.
    private static readonly string[] AllowedTypes = ["RandomNumberGenerator", "CryptographicException"];

    private static readonly string[] ForbiddenNamespaces =
    [
        "System.Security.Cryptography",       // Aes, RSA, ECDsa, SHA256, HMACSHA256, Rfc2898DeriveBytes ...
        "Microsoft.IdentityModel", "System.IdentityModel",   // SymmetricSecurityKey, JWT libraries
        "Microsoft.AspNetCore.DataProtection",// AES-based cookie protection
        "Org.BouncyCastle", "NSec", "Sodium", "Konscious", "BCrypt",
    ];

    // ---- CHECK 1: the algorithms assigned to data ----
    public static void VerifyAssignments()
    {
        foreach (var rule in AlgorithmPolicy.Encryption)
            if (!Asymmetric.Contains(rule.Algorithm))
                throw new ForbiddenCryptographyException($"{rule.Purpose} uses {rule.Algorithm}, which is not asymmetric.");
    }

    // ---- CHECK 2: the compiled code ----
    public static void VerifyCode(Assembly assembly)
    {
        var found = FindForbiddenTypes(assembly.Location);
        if (found.Count > 0)
            throw new ForbiddenCryptographyException(
                "Only our own asymmetric ciphers may be used, but the code refers to: " + string.Join(", ", found));
    }

    public static IReadOnlyList<string> FindForbiddenTypes(string assemblyPath)
    {
        using var file = File.OpenRead(assemblyPath);
        using var image = new PEReader(file);
        var metadata = image.GetMetadataReader();

        return metadata.TypeReferences
            .Select(handle => metadata.GetTypeReference(handle))
            .Select(type => (Namespace: metadata.GetString(type.Namespace), Name: metadata.GetString(type.Name)))
            .Where(type => IsForbidden(type.Namespace, type.Name))
            .Select(type => $"{type.Namespace}.{type.Name}")
            .Distinct().Order().ToList();
    }

    private static bool IsForbidden(string ns, string name) =>
        ForbiddenNamespaces.Any(f => ns == f || ns.StartsWith(f + ".", StringComparison.Ordinal))
        && !(ns == "System.Security.Cryptography" && AllowedTypes.Contains(name));
}
