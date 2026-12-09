using GameOver.Identity.Application.Accounts;

namespace GameOver.Identity.Application.Verification.ConfirmEmail;

internal union AccountToConfirmResult(ParentAccount, VerificationLinkInvalidError);
