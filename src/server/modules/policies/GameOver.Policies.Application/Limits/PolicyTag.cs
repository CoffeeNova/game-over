using System.Security.Cryptography;
using System.Text;

namespace GameOver.Policies.Application.Limits;

// The linked PCs are part of the representation, so linking or unlinking one changes the tag without a new version.
internal static class PolicyTag
{
    private const int HashLength = 16;

    public static string For(int version, IEnumerable<Guid> deviceIds)
    {
        var devices = string.Join('\n', deviceIds.Order().Select(id => id.ToString("D")));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(devices));
        return $"{version}.{Convert.ToHexStringLower(hash)[..HashLength]}";
    }
}
