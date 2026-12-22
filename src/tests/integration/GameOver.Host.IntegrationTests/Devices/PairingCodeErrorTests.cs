using System.Net;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingCodeErrorTests
{
    private PairingTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp() => _host = PairingApi.UseVerifiedParents(await PairingTestHost.Create());

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostPairings_ReturnsIdenticalBodies_WhenCodeIsUnusable()
    {
        // Arrange
        var (parentA, familyA) = await FamilyApi.CreateFamily(_host);
        var (parentB, familyB) = await FamilyApi.CreateFamily(_host);
        var sameFamilyParent = await _host.CreateMemberParent(familyA);
        var expired = await PairingApi.Start(_host);
        var lapsed = await PairingApi.Start(_host);
        var abandoned = await PairingApi.Start(_host);
        await FailOnce(parentA, familyA, lapsed.Code, times: 1);
        await FailOnce(parentA, familyA, abandoned.Code, times: 3);
        _host.Clock.Advance(TimeSpan.FromMinutes(11));
        var claimedByOther = await PairingApi.Start(_host);
        await FailOnce(parentA, familyA, claimedByOther.Code, times: 1);

        // Act
        var bodies = new[]
        {
            await Post(parentA, familyA, PairingApi.UnknownCode),
            await Post(parentA, familyA, "not a code"),
            await Post(parentA, familyA, expired.Code),
            await Post(parentA, familyA, lapsed.Code),
            await Post(parentA, familyA, abandoned.Code),
            await Post(sameFamilyParent, familyA, claimedByOther.Code),
            await Post(parentB, familyB, claimedByOther.Code),
        };

        // Assert
        bodies.Distinct().ShouldHaveSingleItem();
    }

    private async Task FailOnce(TestParent parent, Guid familyId, string code, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            PairingApi.Provider(_host).FailNextCreates = 1;
            using var response = await PairingApi.Confirm(_host, parent, familyId, code);
            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        }
    }

    private async Task<string> Post(TestParent parent, Guid familyId, string code)
    {
        using var response = await PairingApi.Confirm(_host, parent, familyId, code);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        return await PairingApi.BodyWithoutTraceId(response);
    }
}
