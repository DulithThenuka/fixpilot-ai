using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace FixPilot.API.Services;

public sealed class MfaTotpService(IDataProtectionProvider protectionProvider)
{
    private readonly IDataProtector protector =
        protectionProvider.CreateProtector("FixPilot.Auth.MfaSecret.v1");

    public string GenerateSecret() =>
        Base32Encode(RandomNumberGenerator.GetBytes(20));

    public string Protect(string secret) => protector.Protect(secret);

    public string Unprotect(string protectedSecret) =>
        protector.Unprotect(protectedSecret);

    public bool Verify(string protectedSecret, string code, DateTimeOffset now)
    {
        if (code.Length != 6 || code.Any(character => !char.IsAsciiDigit(character)))
            return false;

        var secret = Base32Decode(Unprotect(protectedSecret));
        var currentStep = now.ToUnixTimeSeconds() / 30;
        var supplied = System.Text.Encoding.ASCII.GetBytes(code);
        Span<byte> counter = stackalloc byte[sizeof(long)];
        for (var offset = -1; offset <= 1; offset++)
        {
            BinaryPrimitives.WriteInt64BigEndian(counter, currentStep + offset);
            var digest = HMACSHA1.HashData(secret, counter);
            var index = digest[^1] & 0x0f;
            var value = (BinaryPrimitives.ReadInt32BigEndian(digest.AsSpan(index, 4)) & 0x7fffffff) % 1_000_000;
            var expected = System.Text.Encoding.ASCII.GetBytes(value.ToString("D6"));
            if (CryptographicOperations.FixedTimeEquals(supplied, expected))
                return true;
        }

        return false;
    }

    public static string CreateOtpAuthUri(string email, string secret)
    {
        var label = Uri.EscapeDataString($"FixPilot:{email}");
        return $"otpauth://totp/{label}?secret={secret}&issuer=FixPilot&digits=6&period=30";
    }

    private static string Base32Encode(ReadOnlySpan<byte> data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var result = new System.Text.StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                result.Append(alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0)
            result.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return result.ToString();
    }

    private static byte[] Base32Decode(string value)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var output = new List<byte>(value.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;
        foreach (var character in value.TrimEnd('=').ToUpperInvariant())
        {
            var digit = alphabet.IndexOf(character);
            if (digit < 0)
                throw new FormatException("The stored MFA secret is invalid.");
            buffer = (buffer << 5) | digit;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }
        return output.ToArray();
    }
}
