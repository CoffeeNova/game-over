using GameOver.Host.IntegrationTests.Identity;

namespace GameOver.Host.IntegrationTests.Policies;

internal sealed record PolicyChild(TestParent Owner, Guid FamilyId, Guid ChildId);
