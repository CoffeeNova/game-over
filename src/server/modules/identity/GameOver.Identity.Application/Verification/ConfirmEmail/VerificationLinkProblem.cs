namespace GameOver.Identity.Application.Verification.ConfirmEmail;

public enum VerificationLinkProblem
{
    MissingToken,

    // Includes a used link: confirming deletes the account's pending registrations.
    UnknownToken,
    Expired,
    AccountNotFound,
    AlreadyVerified,
}
