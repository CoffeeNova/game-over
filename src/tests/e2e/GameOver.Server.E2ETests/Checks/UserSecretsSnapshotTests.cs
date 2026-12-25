using GameOver.Server.E2ETests.Provider;

namespace GameOver.Server.E2ETests.Checks;

public sealed class UserSecretsSnapshotTests
{
    [Test]
    public void FindChangedKeys_ReturnsKeyWithoutValue_WhenValueDiffers()
    {
        // Arrange
        var before = Snapshot(("Oidc:ClientId", "id"), ("Oidc:ClientSecret", "old"));
        var after = Snapshot(("Oidc:ClientId", "id"), ("Oidc:ClientSecret", "new"));

        // Act
        var keys = before.FindChangedKeys(after);

        // Assert
        keys.ShouldBe(["Oidc:ClientSecret"]);
    }

    [Test]
    public void FindChangedKeys_ReturnsKey_WhenKeyWasRemoved()
    {
        // Arrange
        var before = Snapshot(("Oidc:ClientId", "id"), ("Oidc:ClientSecret", "secret"));
        var after = Snapshot(("Oidc:ClientId", "id"));

        // Act
        var keys = before.FindChangedKeys(after);

        // Assert
        keys.ShouldBe(["Oidc:ClientSecret"]);
    }

    private static UserSecretsSnapshot Snapshot(params (string Key, string Value)[] values) =>
        new(values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value));
}
