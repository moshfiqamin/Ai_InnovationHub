// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: ASYMMETRIC ALGORITHM #1 — RSA-2048, written from scratch.
// USED FOR: user information, and wrapping the other private keys.
// HOW IT WORKS
//   Key pair : n = p*q, e = 65537, d = e^-1 mod lcm(p-1, q-1)
//   Encrypt  : c = m^e mod n      (public key)
//   Decrypt  : m = c^d mod n      (private key)
//   Padding  : OAEP with SHA-256. It adds randomness, so encrypting
//              the same text twice gives different ciphertext.
//   Long data: split into 190-byte blocks, each encrypted with RSA.
//              No symmetric cipher is involved anywhere.
// ============================================================
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace AiInnovationHub.Api.Security;

public sealed record RsaPublicKey(BigInteger N, BigInteger E)
{
    public string Export() => $"{N:x}.{E:x}";
    public static RsaPublicKey Import(string text)
    {
        var p = KeyText.Split(text, 2);
        return new RsaPublicKey(p[0], p[1]);
    }
}

public sealed record RsaPrivateKey(BigInteger N, BigInteger E, BigInteger D, BigInteger P, BigInteger Q)
{
    // Precomputed values for the Chinese-remainder shortcut in Decrypt.
    internal BigInteger Dp { get; } = D % (P - 1);
    internal BigInteger Dq { get; } = D % (Q - 1);
    internal BigInteger QInverse { get; } = NumberTheory.ModInverse(Q, P);

    public RsaPublicKey Public => new(N, E);
    public string Export() => $"{N:x}.{E:x}.{D:x}.{P:x}.{Q:x}";
    public static RsaPrivateKey Import(string text)
    {
        var p = KeyText.Split(text, 5);
        return new RsaPrivateKey(p[0], p[1], p[2], p[3], p[4]);
    }

    public override string ToString() => "RsaPrivateKey(hidden)";   // never print a private key
}

// Keys are stored as hexadecimal numbers joined by dots.
internal static class KeyText
{
    public static BigInteger[] Split(string text, int expected)
    {
        var parts = text.Trim().Split('.');
        if (parts.Length != expected) throw new FormatException("Unrecognised key format.");
        // The leading 0 stops BigInteger reading the number as negative.
        return parts.Select(p => BigInteger.Parse("0" + p, System.Globalization.NumberStyles.HexNumber)).ToArray();
    }
}

public static class RsaCipher
{
    public const int KeyBits = 2048;
    private const int KeyBytes = KeyBits / 8;                              // 256
    private const int HashBytes = Sha256.HashSize;                         // 32
    public const int MaxBlockData = KeyBytes - 2 * HashBytes - 2;          // 190

    // ---- KEY GENERATION ----
    public static RsaPrivateKey GenerateKey()
    {
        BigInteger e = 65537;
        while (true)
        {
            var p = NumberTheory.RandomPrime(KeyBits / 2);
            var q = NumberTheory.RandomPrime(KeyBits / 2);
            if (p == q) continue;

            var lambda = (p - 1) * (q - 1) / BigInteger.GreatestCommonDivisor(p - 1, q - 1);
            if (!BigInteger.GreatestCommonDivisor(e, lambda).IsOne) continue;
            return new RsaPrivateKey(p * q, e, NumberTheory.ModInverse(e, lambda), p, q);
        }
    }

    // ---- ENCRYPT ANY LENGTH ----
    public static byte[] Encrypt(ReadOnlySpan<byte> data, RsaPublicKey key, string label)
    {
        int blocks = Math.Max(1, (data.Length + MaxBlockData - 1) / MaxBlockData);
        var output = new byte[blocks * KeyBytes];
        for (int i = 0; i < blocks; i++)
        {
            var chunk = data.Slice(i * MaxBlockData, Math.Min(MaxBlockData, data.Length - i * MaxBlockData));
            var m = NumberTheory.FromBytes(PadOaep(chunk, label));
            var c = NumberTheory.ModPow(m, key.E, key.N);
            NumberTheory.ToBytes(c, KeyBytes).CopyTo(output, i * KeyBytes);
        }
        return output;
    }

    // ---- DECRYPT ANY LENGTH ----
    public static byte[] Decrypt(byte[] cipher, RsaPrivateKey key, string label)
    {
        if (cipher.Length == 0 || cipher.Length % KeyBytes != 0)
            throw new CryptographicException("RSA ciphertext has an invalid length.");

        var blocks = new byte[cipher.Length / KeyBytes][];
        Parallel.For(0, blocks.Length, i =>
        {
            var c = NumberTheory.FromBytes(cipher.AsSpan(i * KeyBytes, KeyBytes));
            if (c >= key.N) throw new CryptographicException("RSA ciphertext is out of range.");
            blocks[i] = UnpadOaep(NumberTheory.ToBytes(PrivateOperation(c, key), KeyBytes), label);
        });
        return blocks.SelectMany(b => b).ToArray();
    }

    // c^d mod n, computed separately modulo p and q and then combined
    // (Chinese Remainder Theorem). Same answer, about four times faster.
    private static BigInteger PrivateOperation(BigInteger c, RsaPrivateKey k)
    {
        var mp = NumberTheory.ModPow(c, k.Dp, k.P);
        var mq = NumberTheory.ModPow(c, k.Dq, k.Q);
        var h = NumberTheory.Mod((mp - mq) * k.QInverse, k.P);
        return mq + h * k.Q;
    }

    // ---- OAEP PADDING (RFC 8017) ----
    // block = 00 || maskedSeed || maskedDB,  DB = hash(label) || 00.. || 01 || message
    private static byte[] PadOaep(ReadOnlySpan<byte> message, string label)
    {
        var db = new byte[KeyBytes - HashBytes - 1];
        Sha256.Hash(Encoding.UTF8.GetBytes(label)).CopyTo(db, 0);
        db[db.Length - message.Length - 1] = 1;
        message.CopyTo(db.AsSpan(db.Length - message.Length));

        var seed = RandomNumberGenerator.GetBytes(HashBytes);
        Xor(db, Mask(seed, db.Length));
        Xor(seed, Mask(db, HashBytes));

        var block = new byte[KeyBytes];
        seed.CopyTo(block, 1);
        db.CopyTo(block, 1 + HashBytes);
        return block;
    }

    private static byte[] UnpadOaep(byte[] block, string label)
    {
        var seed = block[1..(1 + HashBytes)];
        var db = block[(1 + HashBytes)..];
        Xor(seed, Mask(db, HashBytes));
        Xor(db, Mask(seed, db.Length));

        bool ok = block[0] == 0;
        ok &= Hmac.AreEqual(db.AsSpan(0, HashBytes), Sha256.Hash(Encoding.UTF8.GetBytes(label)));

        int start = HashBytes;
        while (start < db.Length && db[start] == 0) start++;
        ok &= start < db.Length && db[start] == 1;

        // One message for every failure, so an attacker learns nothing from it.
        if (!ok) throw new CryptographicException("RSA decryption failed: wrong key or altered data.");
        return db[(start + 1)..];
    }

    // MGF1: stretches a short seed into a mask by hashing seed || counter.
    private static byte[] Mask(byte[] seed, int length)
    {
        var output = new byte[length];
        for (int offset = 0, counter = 0; offset < length; offset += HashBytes, counter++)
        {
            byte[] input = [.. seed, (byte)(counter >> 24), (byte)(counter >> 16), (byte)(counter >> 8), (byte)counter];
            Sha256.Hash(input).AsSpan(0, Math.Min(HashBytes, length - offset)).CopyTo(output.AsSpan(offset));
        }
        return output;
    }

    private static void Xor(byte[] target, byte[] mask)
    {
        for (int i = 0; i < target.Length; i++) target[i] ^= mask[i];
    }
}
