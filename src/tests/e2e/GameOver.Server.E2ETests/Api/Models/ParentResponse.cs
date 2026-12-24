namespace GameOver.Server.E2ETests.Api.Models;

internal sealed record ParentResponse(Guid ParentId, bool EmailVerified, string? Login);
