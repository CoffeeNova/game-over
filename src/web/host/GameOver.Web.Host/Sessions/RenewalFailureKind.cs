namespace GameOver.Web.Host.Sessions;

internal enum RenewalFailureKind
{
    Refused,
    InvalidIdToken,
    Unavailable,
    UnreadableAnswer,
    NoNewRefreshToken,
    UnexpectedError,
}
