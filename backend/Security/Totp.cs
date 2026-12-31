// ============================================================
// MODULE : Security (CSE447)
// PURPOSE: Time-based one-time passwords (RFC 6238) — the second
//          factor. The server and the user's authenticator app share
//          a secret; both compute the same 6-digit code from the
//          secret and the current 30-second time step.
// ============================================================
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AiInnovationHub.Api.Security;

public static class Totp
{
    private const int StepSeconds = 30;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string NewSecret() => ToBase32(RandomNumberGenerator.GetBytes(20));

    // The link encoded in the QR code.
    public static string SetupUri(string secret, string account) =>
        $"otpauth://totp/{Uri.EscapeDataString($"AI Innovation Hub:{account}")}" +
        $"?secret={secret}&issuer={Uri.EscapeDataString("AI Innovation Hub")}&algorithm=SHA1&digits=6&period={StepSeconds}";

    public static long CurrentStep(DateTimeOffset now) => now.ToUnixTimeSeconds() / StepSeconds;

    // Returns the time step the code belongs to, or null if it is wrong.
    // One step either side is allowed for clocks that are slightly off.
    public static long? Verify(string secret, string code, DateTimeOffset now)
    {
        var supplied = Encoding.ASCII.GetBytes(code);
        long current = CurrentStep(now);
        long? match = null;
        for (long step = current - 1; step <= current + 1; step++)
            if (Hmac.AreEqual(supplied, Encoding.ASCII.GetBytes(CodeFor(secret, step)))) match = step;
        return match;
    }

    public static string CodeFor(string secret, long step)
    {
        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var mac = Hmac.Sha1Mac(FromBase32(secret), counter);

        // "Dynamic truncation": the last nibble picks which 4 bytes to use.
        int offset = mac[^1] & 0x0F;
        int number = BinaryPrimitives.ReadInt32BigEndian(mac.AsSpan(offset)) & 0x7FFFFFFF;
        return (number % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    public static string ToBase32(byte[] data)
    {
        var output = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0) output.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        return output.ToString();
    }

    public static byte[] FromBase32(string text)
    {
        var output = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in text)
        {
            int value = Base32Alphabet.IndexOf(c);
            if (value < 0) throw new FormatException("Invalid base32 character.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
            buffer &= (1 << bits) - 1;
        }
        return output.ToArray();
    }
}
