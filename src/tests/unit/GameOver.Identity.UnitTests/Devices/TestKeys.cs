using System.Security.Cryptography;

namespace GameOver.Identity.UnitTests.Devices;

internal static class TestKeys
{
    private static readonly Lazy<string> _rsa2048 = new(() => RsaPem(2048));

    public static string Rsa2048 => _rsa2048.Value;

    public static string RsaPem(int bits)
    {
        using var rsa = RSA.Create(bits);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
