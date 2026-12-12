namespace GameOver.Identity.Infrastructure.Parents;

internal sealed record UserInfoResponse(string? Sub, string? Email, bool? EmailVerified);
