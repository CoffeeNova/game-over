using GameOver.BuildingBlocks.Domain.Errors;

namespace GameOver.Identity.Application.Registration.RegisterParent;

public sealed record PasswordRejectedError(IReadOnlyList<string> Codes) : IError;
