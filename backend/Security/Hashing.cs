// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: SHA-256, SHA-1, HMAC and PBKDF2 written from scratch.
// USED BY: PasswordHasher (salted password hashes), RsaCipher (OAEP
//          padding), FieldCipher (e-mail lookup index), Totp (2FA).
// NOTE   : SHA-1 exists only because authenticator apps use
//          HMAC-SHA1 for their 6-digit codes (RFC 6238).
// ============================================================
using System.Buffers.Binary;
using System.Numerics;

namespace AiInnovationHub.Api.Security;

public static class Sha256
{
    public const int HashSize = 32;
    public const int BlockSize = 64;

    private static readonly uint[] InitialState =
    {
        0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19,
    };

    // First 32 bits of the fractional parts of the cube roots of the first 64 primes.
    private static readonly uint[] K =
    {
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
        0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
        0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
        0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
        0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
        0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
    };

    public static byte[] Hash(ReadOnlySpan<byte> data)
    {
        var state = NewState();
        foreach (var block in MerkleDamgard.Pad(data, 0)) Compress(state, block);
        return ToBytes(state);
    }

    internal static uint[] NewState() => (uint[])InitialState.Clone();

    // Finishes a hash whose first `alreadyHashed` bytes are already in `state`.
    internal static byte[] Finish(uint[] state, ReadOnlySpan<byte> rest, long alreadyHashed)
    {
        foreach (var block in MerkleDamgard.Pad(rest, alreadyHashed)) Compress(state, block);
        return ToBytes(state);
    }

    internal static byte[] ToBytes(uint[] state)
    {
        var output = new byte[HashSize];
        for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(i * 4), state[i]);
        return output;
    }

    // The compression function: mixes one 64-byte block into the state.
    internal static void Compress(uint[] state, ReadOnlySpan<byte> block)
    {
        Span<uint> w = stackalloc uint[64];
        for (int i = 0; i < 16; i++) w[i] = BinaryPrimitives.ReadUInt32BigEndian(block.Slice(i * 4, 4));
        for (int i = 16; i < 64; i++)
        {
            uint s0 = BitOperations.RotateRight(w[i - 15], 7) ^ BitOperations.RotateRight(w[i - 15], 18) ^ (w[i - 15] >> 3);
            uint s1 = BitOperations.RotateRight(w[i - 2], 17) ^ BitOperations.RotateRight(w[i - 2], 19) ^ (w[i - 2] >> 10);
            w[i] = w[i - 16] + s0 + w[i - 7] + s1;
        }

        uint a = state[0], b = state[1], c = state[2], d = state[3];
        uint e = state[4], f = state[5], g = state[6], h = state[7];
        for (int i = 0; i < 64; i++)
        {
            uint s1 = BitOperations.RotateRight(e, 6) ^ BitOperations.RotateRight(e, 11) ^ BitOperations.RotateRight(e, 25);
            uint choose = (e & f) ^ (~e & g);
            uint t1 = h + s1 + choose + K[i] + w[i];
            uint s0 = BitOperations.RotateRight(a, 2) ^ BitOperations.RotateRight(a, 13) ^ BitOperations.RotateRight(a, 22);
            uint majority = (a & b) ^ (a & c) ^ (b & c);
            uint t2 = s0 + majority;
            h = g; g = f; f = e; e = d + t1; d = c; c = b; b = a; a = t1 + t2;
        }

        state[0] += a; state[1] += b; state[2] += c; state[3] += d;
        state[4] += e; state[5] += f; state[6] += g; state[7] += h;
    }
}

public static class Sha1
{
    public static byte[] Hash(ReadOnlySpan<byte> data)
    {
        uint h0 = 0x67452301, h1 = 0xEFCDAB89, h2 = 0x98BADCFE, h3 = 0x10325476, h4 = 0xC3D2E1F0;
        var w = new uint[80];

        foreach (var block in MerkleDamgard.Pad(data, 0))
        {
            for (int i = 0; i < 16; i++) w[i] = BinaryPrimitives.ReadUInt32BigEndian(block.AsSpan(i * 4, 4));
            for (int i = 16; i < 80; i++)
                w[i] = BitOperations.RotateLeft(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);

            uint a = h0, b = h1, c = h2, d = h3, e = h4;
            for (int i = 0; i < 80; i++)
            {
                var (f, k) = i switch
                {
                    < 20 => ((b & c) | (~b & d), 0x5A827999u),
                    < 40 => (b ^ c ^ d, 0x6ED9EBA1u),
                    < 60 => ((b & c) | (b & d) | (c & d), 0x8F1BBCDCu),
                    _    => (b ^ c ^ d, 0xCA62C1D6u),
                };
                uint t = BitOperations.RotateLeft(a, 5) + f + e + k + w[i];
                e = d; d = c; c = BitOperations.RotateLeft(b, 30); b = a; a = t;
            }
            h0 += a; h1 += b; h2 += c; h3 += d; h4 += e;
        }

        var output = new byte[20];
        uint[] state = { h0, h1, h2, h3, h4 };
        for (int i = 0; i < 5; i++) BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(i * 4), state[i]);
        return output;
    }
}

// Shared padding rule of SHA-1 and SHA-256: append 0x80, then zeros, then
// the total message length in bits as a 64-bit number.
internal static class MerkleDamgard
{
    public static List<byte[]> Pad(ReadOnlySpan<byte> data, long alreadyHashed)
    {
        int paddedLength = (data.Length + 9 + 63) / 64 * 64;
        var padded = new byte[paddedLength];
        data.CopyTo(padded);
        padded[data.Length] = 0x80;
        BinaryPrimitives.WriteInt64BigEndian(padded.AsSpan(paddedLength - 8), (alreadyHashed + data.Length) * 8);

        var blocks = new List<byte[]>(paddedLength / 64);
        for (int i = 0; i < paddedLength; i += 64) blocks.Add(padded[i..(i + 64)]);
        return blocks;
    }
}

// HMAC(key, m) = H((key ^ opad) || H((key ^ ipad) || m))
public static class Hmac
{
    public static byte[] Sha256Mac(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message) =>
        Compute(key, message, d => Sha256.Hash(d));

    public static byte[] Sha1Mac(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message) =>
        Compute(key, message, d => Sha1.Hash(d));

    private static byte[] Compute(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message, Func<byte[], byte[]> hash)
    {
        var (ipad, opad) = Pads(key, hash);
        var inner = hash([.. ipad, .. message]);
        return hash([.. opad, .. inner]);
    }

    internal static (byte[] ipad, byte[] opad) Pads(ReadOnlySpan<byte> key, Func<byte[], byte[]> hash)
    {
        if (key.Length > 64) key = hash(key.ToArray());   // long keys are hashed first
        var ipad = new byte[64];
        var opad = new byte[64];
        for (int i = 0; i < 64; i++)
        {
            byte k = i < key.Length ? key[i] : (byte)0;
            ipad[i] = (byte)(k ^ 0x36);
            opad[i] = (byte)(k ^ 0x5c);
        }
        return (ipad, opad);
    }

    // Constant-time comparison: the time taken never reveals where two
    // values first differ.
    public static bool AreEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length) return false;
        int difference = 0;
        for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
        return difference == 0;
    }
}

// PBKDF2-HMAC-SHA256 (RFC 8018), 32-byte output.
// Repeats HMAC many times so that guessing passwords is slow.
public static class Pbkdf2
{
    public static byte[] Derive(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, int iterations)
    {
        // The two key pads are the same in every round, so their
        // compression results are computed once and copied.
        var (ipad, opad) = Hmac.Pads(password, d => Sha256.Hash(d));
        var innerStart = Sha256.NewState(); Sha256.Compress(innerStart, ipad);
        var outerStart = Sha256.NewState(); Sha256.Compress(outerStart, opad);

        byte[] u = Sha256.Finish((uint[])innerStart.Clone(), [.. salt, 0, 0, 0, 1], 64);
        u = Sha256.Finish((uint[])outerStart.Clone(), u, 64);
        var result = (byte[])u.Clone();

        // From here every message is exactly 32 bytes, so one fixed block
        // (value + padding + length) is reused.
        var block = new byte[64];
        block[32] = 0x80;
        BinaryPrimitives.WriteInt64BigEndian(block.AsSpan(56), (64 + 32) * 8);
        var state = new uint[8];

        for (int round = 1; round < iterations; round++)
        {
            u.CopyTo(block, 0);
            innerStart.CopyTo(state, 0);
            Sha256.Compress(state, block);
            WriteState(state, block);
            outerStart.CopyTo(state, 0);
            Sha256.Compress(state, block);
            WriteState(state, u);
            for (int i = 0; i < 32; i++) result[i] ^= u[i];
        }
        return result;
    }

    private static void WriteState(uint[] state, byte[] target)
    {
        for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt32BigEndian(target.AsSpan(i * 4), state[i]);
    }
}
