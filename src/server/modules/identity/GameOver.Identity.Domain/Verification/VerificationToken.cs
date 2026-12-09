using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GameOver.Identity.Domain.Verification;

public sealed record VerificationToken(string Value, string Hash)
{
    private const int ByteCount = 32;

    public static VerificationToken New()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteCount));
        return new VerificationToken(value, HashOf(value));
    }

    public static string HashOf(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // The value is the secret that opens the link: it must not reach logs.
    public override string ToString() => nameof(VerificationToken);
}
