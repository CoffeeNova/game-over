namespace GameOver.Server.E2ETests.Api.Models;

// The records in this folder repeat the API's response contracts on purpose, with only the fields the tests read: the
// tests must see the JSON a client sees, so a renamed or missing property fails them.
internal sealed record ParentResponse(Guid ParentId, bool EmailVerified, string? Login);
