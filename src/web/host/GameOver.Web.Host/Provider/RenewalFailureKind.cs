namespace GameOver.Web.Host.Provider;

internal enum RenewalFailureKind
{
    Refused,
    InvalidIdToken,
    Unavailable,
    UnreadableAnswer,
    NoNewRefreshToken,
    UnexpectedError,
}
