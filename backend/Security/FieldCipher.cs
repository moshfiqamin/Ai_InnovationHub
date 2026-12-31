// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: Turns one database field into ciphertext and back.
//   UserData -> RSA          PostData -> ECC (ElGamal)
// STORED FORMAT:  enc$RSA$1$<base64>
//                      |   +-- key version, so old rows stay readable
//                      +------ algorithm
// AUTOMATIC: EncryptedConverter plugs this into Entity Framework.
//   Every save encrypts and every load decrypts, so services work with
//   normal text and cannot forget to encrypt.
// ============================================================
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Caching.Memory;

namespace AiInnovationHub.Api.Security;

public class FieldCipher : IDisposable
{
    private readonly KeyManager _keys;

    // Public-key decryption is slow (milliseconds per block). Recently
    // read values are remembered in this process's memory, never on disk.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 50_000_000 });

    public FieldCipher(KeyManager keys) => _keys = keys;

    // The text every up-to-date value of this purpose starts with.
    public string CurrentPrefix(string purpose) => $"enc${Algorithm(purpose)}${_keys.Current(purpose).Version}$";

    private static string Algorithm(string purpose) => purpose == KeyPurpose.UserData ? "RSA" : "ECC";

    // ---- ENCRYPT ----
    // An empty field stays empty: there is nothing in it to protect.
    public string Encrypt(string purpose, string text)
    {
        if (text.Length == 0) return text;

        var key = _keys.Current(purpose);
        var data = Encoding.UTF8.GetBytes(text);
        var cipher = purpose == KeyPurpose.UserData
            ? RsaCipher.Encrypt(data, key.Rsa!.Public, purpose)
            : EccCipher.Encrypt(data, key.Ecc!.Public);

        var stored = $"enc${Algorithm(purpose)}${key.Version}${Convert.ToBase64String(cipher)}";
        Remember(stored, text);
        return stored;
    }

    // ---- DECRYPT ----
    public string Decrypt(string purpose, string stored)
    {
        if (stored.Length == 0) return stored;
        if (_cache.TryGetValue(stored, out string? known)) return known!;

        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "enc" || parts[1] != Algorithm(purpose) || !int.TryParse(parts[2], out int version))
            throw new CryptographicException($"A {purpose} field is not encrypted as expected.");

        var key = _keys.Get(purpose, version);
        var cipher = Convert.FromBase64String(parts[3]);
        var data = purpose == KeyPurpose.UserData
            ? RsaCipher.Decrypt(cipher, key.Rsa!, purpose)
            : EccCipher.Decrypt(cipher, key.Ecc!);

        var text = Encoding.UTF8.GetString(data);
        Remember(stored, text);
        return text;
    }

    private void Remember(string stored, string text) =>
        _cache.Set(stored, text, new MemoryCacheEntryOptions { Size = stored.Length + text.Length });

    // ---- E-MAIL LOOKUP ----
    // Encryption is randomised, so the same address never encrypts the same
    // way twice and cannot be searched for. This keyed fingerprint can be
    // matched at login but cannot be reversed or guessed without the key.
    public string EmailIndex(string email) =>
        Convert.ToHexString(Hmac.Sha256Mac(
            _keys.Current(KeyPurpose.EmailIndex).Hmac!,
            Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));

    public void Dispose()
    {
        _cache.Dispose();
        GC.SuppressFinalize(this);
    }
}

// ---- The Entity Framework hook ----
public class EncryptedConverter(FieldCipher cipher, string purpose)
    : ValueConverter<string, string>(text => cipher.Encrypt(purpose, text), stored => cipher.Decrypt(purpose, stored))
{
    public string Purpose { get; } = purpose;
}
