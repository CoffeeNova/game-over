using System.Security.Cryptography;

namespace GameOver.Server.E2ETests.Devices;

internal static class UserCodes
{
    public const string Alphabet = "BCDFGHJKLMNPQRSTVWXZ";

    public static string NewUnknown() => RandomNumberGenerator.GetString(Alphabet, 8);
}
