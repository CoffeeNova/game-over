using GameOver.Server.E2ETests.Parents;

namespace GameOver.Server.E2ETests.Scenarios;

internal sealed record FamilyOwner(ParentSession Parent, Guid FamilyId);
