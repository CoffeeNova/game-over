using GameOver.BuildingBlocks.Domain.Errors;

namespace GameOver.Identity.Application.Verification.ConfirmEmail;

// One error for an unknown, expired, and used link, so a response never tells which it was.
public sealed record VerificationLinkInvalidError : IError;
