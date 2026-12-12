using System.Globalization;
using GameOver.BuildingBlocks.Contracts.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;

namespace GameOver.Identity.Api.Pages;

// The page language comes from the locale query parameter, then from Accept-Language. Both go through the fixed list
// of product locales, so neither is ever parsed into a culture directly.
internal static class PageLocalization
{
    public const string LocaleParameter = "locale";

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
                var requested = context.Request.Query[LocaleParameter].ToString();
                var header = context.Request.Headers.AcceptLanguage.ToString();
                var locale = Locale.FromRequest(requested, header);
                return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(locale.Tag));
            })
        );
        return options;
    }
}
