using System.Net;
using System.Security.Cryptography;

namespace OpenIddictSpike.FlowTests;

/// <summary>Two instances stand in for the API before and after a restart or a deploy.</summary>
public sealed class SigningKeyTests
{
    private readonly List<SpikeFactory> _factories = [];

    [TearDown]
    public async Task DisposeServers()
    {
        foreach (var factory in _factories)
            await factory.DisposeAsync();
        _factories.Clear();
    }

    [Test]
    public async Task AccessToken_IsAccepted_ByAnotherInstanceWithConfiguredKeys()
    {
        // Arrange
        using var rsa = RSA.Create(2048);
        var keys = new Dictionary<string, string>
        {
            ["Spike:SigningKeyPem"] = rsa.ExportPkcs8PrivateKeyPem(),
            ["Spike:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        };
        var database = PostgresFixture.NewDatabase();
        var issuer = Server(database, keys);
        var tokens = await Flows.PairDevice(issuer);
        var other = Server(database, keys);
        using var client = other.CreateClient();

        // Act
        using var response = await Flows.CallMe(client, tokens.AccessToken!);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task AccessToken_IsRejected_ByAnotherInstanceWithEphemeralKeys()
    {
        // Arrange
        var database = PostgresFixture.NewDatabase();
        var issuer = Server(database);
        var tokens = await Flows.PairDevice(issuer);
        var other = Server(database);
        using var client = other.CreateClient();

        // Act
        using var response = await Flows.CallMe(client, tokens.AccessToken!);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private SpikeFactory Server(string database, Dictionary<string, string>? settings = null)
    {
        var factory = new SpikeFactory(database, settings);
        _factories.Add(factory);
        return factory;
    }
}
