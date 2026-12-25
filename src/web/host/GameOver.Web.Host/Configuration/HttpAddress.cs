using System.Diagnostics.CodeAnalysis;

namespace GameOver.Web.Host.Configuration;

internal static class HttpAddress
{
    public static bool TryParse(string? value, [NotNullWhen(true)] out Uri? address) =>
        Uri.TryCreate(value, UriKind.Absolute, out address)
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp);

    extension(Uri address)
    {
        public bool IsHttps => address.Scheme == Uri.UriSchemeHttps;

        public bool IsOriginOnly => address is { AbsolutePath: "/", Query: "", Fragment: "", UserInfo: "" };
    }
}
