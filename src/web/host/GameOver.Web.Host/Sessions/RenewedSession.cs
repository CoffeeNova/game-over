namespace GameOver.Web.Host.Sessions;

// A request feature: the answer to this request writes the renewed cookie of this session.
internal sealed record RenewedSession(string Id);
