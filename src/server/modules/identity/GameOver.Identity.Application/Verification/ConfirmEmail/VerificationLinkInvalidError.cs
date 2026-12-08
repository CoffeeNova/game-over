using GameOver.BuildingBlocks.Domain.Errors;

namespace GameOver.Identity.Application.Verification.ConfirmEmail;

// One error for every bad link, so a response never tells which it was; Problem is for logs only.
public sealed record VerificationLinkInvalidError(VerificationLinkProblem Problem) : IError;
