namespace GameOver.Web.Host.Csrf;

internal static class CsrfEndpointExtensions
{
    extension<TBuilder>(TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        public TBuilder RequireCsrf(CsrfCheck check) => builder.WithMetadata(new CsrfMetadata(check));
    }
}
