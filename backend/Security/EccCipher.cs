// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: ASYMMETRIC ALGORITHM #2 — Elliptic-curve ElGamal on the
//          NIST P-256 curve, written from scratch.
// USED FOR: ideas, posts, comments and everything derived from them.
// HOW IT WORKS
//   Curve    : y^2 = x^3 - 3x + b  (mod p)
//   Key pair : private d (random number), public Q = d*G
//   Encrypt  : text -> curve point M, random k,
//              C1 = k*G,  C2 = M + k*Q
//   Decrypt  : M = C2 - d*C1      because d*C1 = d*k*G = k*Q
//   Long text: split into 30-byte chunks; each chunk becomes its own
//              point with its own fresh k.
// WHY NOT ECIES: ECIES encrypts the data with a symmetric cipher
//   (AES) and uses the curve only for the key. The project forbids
//   symmetric encryption, so the text itself is placed on the curve.
// ============================================================
using System.Numerics;
using System.Security.Cryptography;

namespace AiInnovationHub.Api.Security;

// ---- A point on the curve (affine coordinates) ----
public readonly record struct EcPoint(BigInteger X, BigInteger Y, bool IsInfinity = false)
{
    public static readonly EcPoint Infinity = new(0, 0, true);
}

public sealed record EccPublicKey(EcPoint Q)
{
    public string Export() => $"{Q.X:x}.{Q.Y:x}";
    public static EccPublicKey Import(string text)
    {
        var p = KeyText.Split(text, 2);
        var q = new EcPoint(p[0], p[1]);
        if (!P256.IsOnCurve(q)) throw new CryptographicException("Public key is not a point on P-256.");
        return new EccPublicKey(q);
    }
}

public sealed record EccPrivateKey(BigInteger D, EccPublicKey Public)
{
    public string Export() => $"{D:x}";
    public static EccPrivateKey Import(string text)
    {
        var d = KeyText.Split(text, 1)[0];
        return new EccPrivateKey(d, new EccPublicKey(P256.Multiply(P256.G, d)));
    }

    public override string ToString() => "EccPrivateKey(hidden)";
}

// ---- Curve arithmetic ----
public static class P256
{
    private static BigInteger Hex(string h) => BigInteger.Parse("0" + h, System.Globalization.NumberStyles.HexNumber);

    public static readonly BigInteger P = Hex("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff");
    public static readonly BigInteger B = Hex("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b");
    public static readonly BigInteger N = Hex("ffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551");
    public static readonly EcPoint G = new(
        Hex("6b17d1f2e12c4247f8bce6e563a440f277037d812deb33a0f4a13945d898c296"),
        Hex("4fe342e2fe1a7f9b8ee7eb4a7c0f9e162bce33576b315ececbb6406837bf51f5"));

    // Right-hand side of the curve equation: x^3 - 3x + b
    public static BigInteger CurveY2(BigInteger x) => NumberTheory.Mod((x * x - 3) * x + B, P);

    public static bool IsOnCurve(EcPoint a) =>
        !a.IsInfinity && a.X.Sign >= 0 && a.Y.Sign >= 0 && a.X < P && a.Y < P && a.Y * a.Y % P == CurveY2(a.X);

    // Square root mod p. Works because p = 3 (mod 4).
    public static bool TrySqrt(BigInteger value, out BigInteger root)
    {
        root = NumberTheory.ModPow(value, (P + 1) / 4, P);
        return root * root % P == value;
    }

    public static EcPoint Negate(EcPoint a) => a.IsInfinity ? a : new EcPoint(a.X, (P - a.Y) % P);

    public static EcPoint Add(EcPoint a, EcPoint b) => ToAffine(Add(ToJacobian(a), ToJacobian(b)));

    // ---- Scalar multiplication: k*A by double-and-add, 4 bits at a time ----
    public static EcPoint Multiply(EcPoint a, BigInteger k)
    {
        var table = new Jacobian[16];
        table[0] = new Jacobian(1, 1, 0);
        table[1] = ToJacobian(a);
        for (int i = 2; i < 16; i++) table[i] = Add(table[i - 1], table[1]);

        var result = table[0];
        foreach (var b in NumberTheory.Mod(k, N).ToByteArray(isUnsigned: true, isBigEndian: true))
        {
            result = Add(Double(Double(Double(Double(result)))), table[b >> 4]);
            result = Add(Double(Double(Double(Double(result)))), table[b & 15]);
        }
        return ToAffine(result);
    }

    // Jacobian form (x = X/Z^2, y = Y/Z^3) avoids a slow modular
    // inverse in every step; only one is needed at the very end.
    private readonly record struct Jacobian(BigInteger X, BigInteger Y, BigInteger Z);

    private static Jacobian ToJacobian(EcPoint a) => a.IsInfinity ? new(1, 1, 0) : new(a.X, a.Y, 1);

    private static EcPoint ToAffine(Jacobian a)
    {
        if (a.Z.IsZero) return EcPoint.Infinity;
        var inverse = NumberTheory.ModInverse(a.Z, P);
        var inverse2 = inverse * inverse % P;
        return new EcPoint(NumberTheory.Mod(a.X * inverse2, P), NumberTheory.Mod(a.Y * inverse2 % P * inverse, P));
    }

    private static Jacobian Double(Jacobian a)
    {
        if (a.Z.IsZero || a.Y.IsZero) return new(1, 1, 0);
        var delta = a.Z * a.Z % P;
        var gamma = a.Y * a.Y % P;
        var beta = a.X * gamma % P;
        var alpha = 3 * (a.X - delta) * (a.X + delta) % P;
        var x = (alpha * alpha - 8 * beta) % P;
        var z = 2 * a.Y * a.Z % P;
        var y = (alpha * (4 * beta - x) - 8 * gamma * gamma) % P;
        return new Jacobian(x, y, z);
    }

    private static Jacobian Add(Jacobian a, Jacobian b)
    {
        if (a.Z.IsZero) return b;
        if (b.Z.IsZero) return a;
        var z1 = a.Z * a.Z % P;
        var z2 = b.Z * b.Z % P;
        var u1 = a.X * z2 % P;
        var s1 = a.Y * z2 % P * b.Z % P;
        var h = NumberTheory.Mod(b.X * z1 - u1, P);
        var r = NumberTheory.Mod(b.Y * z1 % P * a.Z - s1, P);
        if (h.IsZero) return r.IsZero ? Double(a) : new Jacobian(1, 1, 0);

        var h2 = h * h % P;
        var h3 = h2 * h % P;
        var v = u1 * h2 % P;
        var x = (r * r - h3 - 2 * v) % P;
        var y = (r * (v - x) - s1 * h3) % P;
        return new Jacobian(x, y, a.Z * b.Z % P * h % P);
    }
}

// ---- The cipher ----
public static class EccCipher
{
    private const int ChunkData = 30;        // message bytes carried by one point
    private const int ChunkCipher = 4 * 32;  // C1.x, C1.y, C2.x, C2.y

    public static EccPrivateKey GenerateKey()
    {
        var d = NumberTheory.RandomBelow(P256.N);
        return new EccPrivateKey(d, new EccPublicKey(P256.Multiply(P256.G, d)));
    }

    public static byte[] Encrypt(ReadOnlySpan<byte> data, EccPublicKey key)
    {
        // Pad to whole chunks: 0x80, then zeros.
        var padded = new byte[(data.Length / ChunkData + 1) * ChunkData];
        data.CopyTo(padded);
        padded[data.Length] = 0x80;

        var output = new byte[padded.Length / ChunkData * ChunkCipher];
        Parallel.For(0, padded.Length / ChunkData, i =>
        {
            var m = Encode(padded.AsSpan(i * ChunkData, ChunkData));
            var k = NumberTheory.RandomBelow(P256.N);     // must be fresh for every chunk
            var c1 = P256.Multiply(P256.G, k);
            var c2 = P256.Add(m, P256.Multiply(key.Q, k));
            // C2 is the point at infinity with probability 2^-256; it
            // cannot be written down, so refuse rather than store garbage.
            if (c2.IsInfinity) throw new CryptographicException("ECC encryption failed. Please retry.");

            int at = i * ChunkCipher;
            foreach (var number in new[] { c1.X, c1.Y, c2.X, c2.Y })
            {
                NumberTheory.ToBytes(number, 32).CopyTo(output, at);
                at += 32;
            }
        });
        return output;
    }

    public static byte[] Decrypt(byte[] cipher, EccPrivateKey key)
    {
        if (cipher.Length == 0 || cipher.Length % ChunkCipher != 0)
            throw new CryptographicException("ECC ciphertext has an invalid length.");

        var padded = new byte[cipher.Length / ChunkCipher * ChunkData];
        Parallel.For(0, cipher.Length / ChunkCipher, i =>
        {
            var c1 = ReadPoint(cipher, i * ChunkCipher);
            var c2 = ReadPoint(cipher, i * ChunkCipher + 64);
            var m = P256.Add(c2, P256.Negate(P256.Multiply(c1, key.D)));
            Decode(m).CopyTo(padded, i * ChunkData);
        });

        int end = padded.Length - 1;
        while (end >= 0 && padded[end] == 0) end--;
        if (end < 0 || padded[end] != 0x80)
            throw new CryptographicException("ECC decryption failed: wrong key or altered data.");
        return padded[..end];
    }

    // ---- TEXT -> POINT (Koblitz encoding) ----
    // x = 00 || 30 message bytes || counter. About half of all x values
    // lie on the curve, so the counter is raised until one does.
    private static EcPoint Encode(ReadOnlySpan<byte> chunk)
    {
        var bytes = new byte[32];
        chunk.CopyTo(bytes.AsSpan(1));
        for (int counter = 0; counter < 256; counter++)
        {
            bytes[31] = (byte)counter;
            var x = NumberTheory.FromBytes(bytes);
            if (P256.TrySqrt(P256.CurveY2(x), out var y)) return new EcPoint(x, y);
        }
        throw new CryptographicException("Text could not be mapped to the curve.");   // chance 2^-256
    }

    private static byte[] Decode(EcPoint m)
    {
        var bytes = NumberTheory.ToBytes(m.X, 32);
        if (m.IsInfinity || bytes[0] != 0)
            throw new CryptographicException("ECC decryption failed: wrong key or altered data.");
        return bytes[1..31];
    }

    private static EcPoint ReadPoint(byte[] source, int at)
    {
        var point = new EcPoint(
            NumberTheory.FromBytes(source.AsSpan(at, 32)), NumberTheory.FromBytes(source.AsSpan(at + 32, 32)));
        // Rejecting points off the curve blocks invalid-curve attacks on the key.
        if (!P256.IsOnCurve(point)) throw new CryptographicException("ECC ciphertext is not on the curve.");
        return point;
    }
}
