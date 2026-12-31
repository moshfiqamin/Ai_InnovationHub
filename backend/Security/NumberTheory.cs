// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: The number theory both ciphers are built on: modular
//          exponentiation, modular inverse, prime generation.
// NOTE   : BigInteger is used only as a container for large numbers
//          (+ - * %). No cryptographic library function is called.
//          RandomNumberGenerator supplies unpredictable bits from the
//          operating system; it is a random source, not a cipher.
// ============================================================
using System.Numerics;
using System.Security.Cryptography;

namespace AiInnovationHub.Api.Security;

public static class NumberTheory
{
    // ---- value^exponent mod modulus ----
    // Square-and-multiply, reading the exponent four bits at a time.
    public static BigInteger ModPow(BigInteger value, BigInteger exponent, BigInteger modulus)
    {
        var table = new BigInteger[16];
        table[0] = BigInteger.One;
        table[1] = Mod(value, modulus);
        for (int i = 2; i < 16; i++) table[i] = table[i - 1] * table[1] % modulus;

        var result = BigInteger.One;
        foreach (var b in exponent.ToByteArray(isUnsigned: true, isBigEndian: true))
        {
            result = Square4(result, modulus) * table[b >> 4] % modulus;
            result = Square4(result, modulus) * table[b & 15] % modulus;
        }
        return result;
    }

    private static BigInteger Square4(BigInteger x, BigInteger m)
    {
        for (int i = 0; i < 4; i++) x = x * x % m;
        return x;
    }

    // ---- Remainder that is never negative ----
    public static BigInteger Mod(BigInteger value, BigInteger modulus)
    {
        var r = value % modulus;
        return r.Sign < 0 ? r + modulus : r;
    }

    // ---- Extended Euclid: the x for which value * x = 1 (mod modulus) ----
    public static BigInteger ModInverse(BigInteger value, BigInteger modulus)
    {
        BigInteger r0 = modulus, r1 = Mod(value, modulus), t0 = 0, t1 = 1;
        while (!r1.IsZero)
        {
            var q = r0 / r1;
            (r0, r1) = (r1, r0 - q * r1);
            (t0, t1) = (t1, t0 - q * t1);
        }
        if (!r0.IsOne) throw new ArithmeticException("Value has no inverse for this modulus.");
        return Mod(t0, modulus);
    }

    // ---- Uniform random number in [1, max) ----
    public static BigInteger RandomBelow(BigInteger max)
    {
        int bits = (int)max.GetBitLength();
        var bytes = new byte[(bits + 7) / 8];
        while (true)
        {
            RandomNumberGenerator.Fill(bytes);
            bytes[0] &= (byte)(0xFF >> (bytes.Length * 8 - bits));
            var candidate = FromBytes(bytes);
            if (!candidate.IsZero && candidate < max) return candidate;   // retry keeps it unbiased
        }
    }

    // ---- Random prime with exactly `bits` bits ----
    public static BigInteger RandomPrime(int bits)
    {
        var bytes = new byte[bits / 8];
        while (true)
        {
            RandomNumberGenerator.Fill(bytes);
            bytes[0] |= 0xC0;      // top two bits set, so p*q has full length
            bytes[^1] |= 1;        // odd
            var candidate = FromBytes(bytes);
            if (IsProbablePrime(candidate)) return candidate;
        }
    }

    private static readonly int[] SmallPrimes =
        Enumerable.Range(2, 1998).Where(n => Enumerable.Range(2, (int)Math.Sqrt(n) - 1).All(d => n % d != 0)).ToArray();

    // ---- Miller-Rabin primality test ----
    // A composite number survives one round with probability under 1/4,
    // so 40 rounds leave a chance below 2^-80.
    public static bool IsProbablePrime(BigInteger n, int rounds = 40)
    {
        if (n < 2) return false;
        foreach (var p in SmallPrimes)
        {
            if (n == p) return true;
            if (n % p == 0) return false;
        }

        // n - 1 = d * 2^r with d odd
        var d = n - 1;
        int r = 0;
        while (d.IsEven) { d >>= 1; r++; }

        for (int i = 0; i < rounds; i++)
        {
            var x = ModPow(RandomBelow(n - 2) + 1, d, n);
            if (x.IsOne || x == n - 1) continue;

            bool composite = true;
            for (int j = 1; j < r && composite; j++)
            {
                x = x * x % n;
                if (x == n - 1) composite = false;
            }
            if (composite) return false;
        }
        return true;
    }

    // ---- Big-endian byte conversions ----
    public static BigInteger FromBytes(ReadOnlySpan<byte> bytes) => new(bytes, isUnsigned: true, isBigEndian: true);

    public static byte[] ToBytes(BigInteger value, int length)
    {
        var raw = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        if (raw.Length > length) throw new ArgumentException("Number does not fit in the requested length.");
        var output = new byte[length];
        raw.CopyTo(output, length - raw.Length);
        return output;
    }
}
