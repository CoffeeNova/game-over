using System.Net;
using GameOver.Identity.Contracts.Parents;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public sealed class ParentProfilesTests
{
    private ParentTokenTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() => _host = await ParentTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [Test]
    public async Task List_ReturnsLoginAndEmail_WhenParentsExist()
    {
        // Arrange
        var pat = await CreateParent("Pat", "pat@example.com");
        var sam = await CreateParent("Sam", "sam@example.com");

        // Act
        var profiles = await List([pat, sam]);

        // Assert
        profiles.Count.ShouldBe(2);
        profiles.ShouldContain(new ParentProfileModel(pat, "Pat", "pat@example.com"));
        profiles.ShouldContain(new ParentProfileModel(sam, "Sam", "sam@example.com"));
    }

    [Test]
    public async Task List_LeavesOutUnknownIds_WhenIdIsUnknown()
    {
        // Arrange
        var pat = await CreateParent("Pat", "pat@example.com");

        // Act
        var profiles = await List([pat, Guid.NewGuid()]);

        // Assert
        profiles.ShouldHaveSingleItem().ParentId.ShouldBe(pat);
    }

    [Test]
    public async Task List_ReturnsEmpty_WhenNoIds()
    {
        // Arrange

        // Act
        var profiles = await List([]);

        // Assert
        profiles.ShouldBeEmpty();
    }

    [Test]
    public async Task List_ReturnsOneEntryPerParent_WhenIdIsRepeated()
    {
        // Arrange
        var pat = await CreateParent("Pat", "pat@example.com");

        // Act
        var profiles = await List([pat, pat]);

        // Assert
        profiles.ShouldHaveSingleItem().ParentId.ShouldBe(pat);
    }

    // The issuer's userinfo answer is shared, so parents are created one after another with fresh tokens.
    private async Task<Guid> CreateParent(string givenName, string email)
    {
        _host.Issuer.GivenName = givenName;
        _host.Issuer.Email = email;
        _host.Issuer.EmailVerified = true;
        var token = _host.Issuer.Issue(Guid.NewGuid().ToString());
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Post, "/api/v1/parents"), token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var parent = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);
        return parent.ShouldNotBeNull().ParentId;
    }

    private async Task<IReadOnlyList<ParentProfileModel>> List(IReadOnlyCollection<Guid> parentIds)
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IParentProfiles>();
        return await profiles.List(parentIds, Cancellation);
    }
}
