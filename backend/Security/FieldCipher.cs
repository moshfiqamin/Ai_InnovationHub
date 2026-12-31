// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: Turns one database field into ciphertext and back.
//   AlgorithmPolicy decides the algorithm: RSA or ECC (ElGamal).
// STORED FORMAT:  enc$RSA$1$<ciphertext>$<integrity tag>
//                      |   +-- key version, so old rows stay readable
//                      +------ algorithm
// The tag (IntegrityMac) is checked before anything is decrypted.
// AUTOMATIC: EncryptedConverter plugs this into Entity Framework.
//   Every save encrypts and every load decrypts, so services work with
//   normal text and cannot forget to encrypt.
// ============================================================
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Caching.Memory;

namespace AiInnovationHub.Api.Security;

public class FieldCipher : IDisposable
{
    private readonly KeyManager _keys;
    private readonly IntegrityMac _mac;

    // Public-key decryption is slow (milliseconds per block). Recently
    // read values are remembered in this process's memory, never on disk.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 50_000_000 });

    public FieldCipher(KeyManager keys, IntegrityMac mac) { _keys = keys; _mac = mac; }

    // `context` names the column ("User.Email"). It is part of the tag, so a
    // value moved to another column is rejected.
    public static string Context(string entity, string column) => $"{entity}.{column}";

    // True when a stored value already uses the newest key of its purpose.
    public bool IsCurrent(string purpose, string stored) =>
        stored.Split('$') is ["enc", var algorithm, var version, _, _]
        && algorithm == AlgorithmPolicy.For(purpose) && version == _keys.Current(purpose).Version.ToString();

    // ---- ENCRYPT ----
    // An empty field stays empty: there is nothing in it to protect.
    public string Encrypt(string purpose, string context, string text)
    {
        if (text.Length == 0) return text;

        var key = _keys.Current(purpose);
        var algorithm = AlgorithmPolicy.For(purpose);
        var version = key.Version.ToString();
        var cipher = Convert.ToBase64String(AlgorithmPolicy.Encrypt(Encoding.UTF8.GetBytes(text), key));

        var stored = $"enc${algorithm}${version}${cipher}${_mac.FieldTag(context, algorithm, version, cipher)}";
        Remember(context, stored, text);
        return stored;
    }

    // ---- DECRYPT ----
    public string Decrypt(string purpose, string context, string stored)
    {
        if (stored.Length == 0) return stored;
        if (_cache.TryGetValue((context, stored), out string? known)) return known!;

        // ---- 1. INTEGRITY FIRST ----
        if (!HasValidTag(context, stored) || stored.Split('$')[1] != AlgorithmPolicy.For(purpose))
            throw new IntegrityException($"A value in {context} was modified outside the application.");

        // ---- 2. THEN DECRYPT ----
        var text = DecryptParts(purpose, stored.Split('$'));
        Remember(context, stored, text);
        return text;
    }

    // Only for upgrading a database written before integrity tags existed.
    public string DecryptUntagged(string purpose, string stored) => DecryptParts(purpose, stored.Split('$'));

    private string DecryptParts(string purpose, string[] parts)
    {
        if (parts.Length is not (4 or 5) || parts[0] != "enc" || parts[1] != AlgorithmPolicy.For(purpose)
            || !int.TryParse(parts[2], out int version))
            throw new CryptographicException($"A {purpose} field is not encrypted as expected.");

        return Encoding.UTF8.GetString(AlgorithmPolicy.Decrypt(Convert.FromBase64String(parts[3]), _keys.Get(purpose, version)));
    }

    // ---- CHECK WITHOUT DECRYPTING ----
    // Empty and missing values hold nothing here; the row tag covers them.
    public bool IsAuthentic(string entity, string column, string? stored) =>
        string.IsNullOrEmpty(stored) || HasValidTag(Context(entity, column), stored);

    private bool HasValidTag(string context, string stored) =>
        stored.Split('$') is ["enc", var algorithm, var version, var cipher, var tag]
        && IntegrityMac.Matches(_mac.FieldTag(context, algorithm, version, cipher), tag);

    private void Remember(string context, string stored, string text) =>
        _cache.Set((context, stored), text, new MemoryCacheEntryOptions { Size = stored.Length + text.Length });

    // ---- LOOKUPS ----
    // Encryption is randomised, so the same address never encrypts the same
    // way twice and cannot be searched for. This keyed fingerprint can be
    // matched at login but cannot be reversed or guessed without the key.
    public string EmailIndex(string email) => Fingerprint(email.Trim().ToLowerInvariant());

    // Same idea for community names, which must be unique. "community:"
    // keeps the two kinds of fingerprint apart.
    public string CommunityNameIndex(string name) => Fingerprint("community:" + name.Trim());

    private string Fingerprint(string text) =>
        Convert.ToHexString(Hmac.Sha256Mac(_keys.Current(KeyPurpose.EmailIndex).Hmac!, Encoding.UTF8.GetBytes(text)));

    public void Dispose()
    {
        _cache.Dispose();
        GC.SuppressFinalize(this);
    }
}

// ---- The Entity Framework hooks ----
public class EncryptedConverter(FieldCipher cipher, string purpose, string context)
    : ValueConverter<string, string>(text => cipher.Encrypt(purpose, context, text),
                                     stored => cipher.Decrypt(purpose, context, stored));

public class EncryptedDecimalConverter(FieldCipher cipher, string purpose, string context)
    : ValueConverter<decimal, string>(
        number => cipher.Encrypt(purpose, context, number.ToString(CultureInfo.InvariantCulture)),
        stored => decimal.Parse(cipher.Decrypt(purpose, context, stored), CultureInfo.InvariantCulture));
