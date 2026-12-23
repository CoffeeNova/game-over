namespace GameOver.Web.Host.Sessions;

// Marks an endpoint that reads the session as the cookie holds it, without a renewal.
internal sealed record WithoutRenewalMetadata;
