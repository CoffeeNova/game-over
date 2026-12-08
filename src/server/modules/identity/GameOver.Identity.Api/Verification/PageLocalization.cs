using System.Globalization;
using GameOver.BuildingBlocks.Contracts.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;

namespace GameOver.Identity.Api.Verification;

// The page language comes from Accept-Language through the same fixed list of seven that registration uses, so the
// header is never parsed into a culture directly.
internal static class PageLocalization
{
    public static RequestLocalizationOptions Options { get; } = CreateOptions();

    private static RequestLocalizationOptions CreateOptions()
    {
        List<CultureInfo> cultures = [.. Locale.All.Select(locale => new CultureInfo(locale.Tag))];
        var options = new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture(Locale.Default.Tag),
            SupportedCultures = cultures,
            SupportedUICultures = cultures,
        };
        options.RequestCultureProviders.Clear();
        options.RequestCultureProviders.Add(
            new CustomRequestCultureProvider(context =>
            {
                var header = context.Request.Headers.AcceptLanguage.ToString();
                var locale = Locale.FromRequest(null, header);
                return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(locale.Tag));
            })
        );
        return options;
    }
}
