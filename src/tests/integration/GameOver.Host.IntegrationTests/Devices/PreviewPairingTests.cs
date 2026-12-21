using System.Net;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Shared.Contracts.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PreviewPairingTests
{
    private PairingTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp() => _host = PairingApi.UseVerifiedParents(await PairingTestHost.Create());

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostPreview_ReturnsStartValues_WhenCodeIsPending()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        var startedAt = _host.Clock.GetUtcNow();

        // Act
        using var response = await PairingApi.Preview(_host, owner, familyId, pairing.Code);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = await FamilyApi.Read<PairingPreviewResponse>(response);
        preview.ShouldBe(
            new PairingPreviewResponse(PairingTestHost.SampleOs, PairingTestHost.SampleVersion, startedAt)
        );
        (await PairingApi.PollStatus(_host, pairing.Id)).ShouldBe("pending");
        (await PairingApi.Stored(_host, pairing.Id)).DeviceId.ShouldBeNull();
    }

    [Test]
    public async Task PostPreview_AcceptsLowerCaseCodeWithSpaces_WhenCodeIsPending()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);

        // Act
        using var response = await PairingApi.Preview(
            _host,
            owner,
            familyId,
            pairing.Code.ToLowerInvariant().Replace("-", " ")
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task PostPreview_ReturnsCodeError_WhenCodeIsUnknown()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);

        // Act
        using var response = await PairingApi.Preview(_host, owner, familyId, PairingApi.UnknownCode);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PairingApi.UserCodeErrors(response)).ShouldBe([PairingApi.CodeErrorText]);
    }

    [Test]
    public async Task PostPreview_ReturnsNotFound_WhenFamilyBelongsToOtherParent()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);

        // Act / Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => PairingApi.PreviewRequest(familyId, pairing.Code));
    }

    [Test]
    public async Task PostPreview_ReturnsUnauthorized_WhenTokenIsMissing()
    {
        // Act
        using var response = await _host.Client.SendAsync(
            PairingApi.PreviewRequest(Guid.NewGuid(), PairingApi.UnknownCode),
            Cancellation
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PostPreview_ReturnsUnauthorized_WhenCalledByDevice()
    {
        // Arrange
        var device = await _host.CreateDevice(Guid.NewGuid());

        // Act
        using var response = await _host.Send(
            PairingApi.PreviewRequest(Guid.NewGuid(), PairingApi.UnknownCode),
            device.Token
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PostPreview_ReturnsPayloadTooLarge_WhenBodyExceedsLimit()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var request = PairingApi.PreviewRequest(familyId, PairingApi.UnknownCode);
        request.Content = new StringContent(
            $$"""{"familyId":"{{familyId}}","userCode":"{{new string('a', 9000)}}"}""",
            System.Text.Encoding.UTF8,
            "application/json"
        );

        // Act
        using var response = await _host.Send(request, owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Test]
    public async Task PostPreview_LogsNoPersonalData_WhenPreviewing()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        _host.ClearLogs();

        // Act
        using var found = await PairingApi.Preview(_host, owner, familyId, pairing.Code);
        using var unknown = await PairingApi.Preview(_host, owner, familyId, PairingApi.UnknownCode);

        // Assert
        var logs = string.Join('\n', _host.LogTexts());
        logs.ShouldNotContain(pairing.Code);
        logs.ShouldNotContain(pairing.Code.Replace("-", string.Empty));
        logs.ShouldNotContain(PairingTestHost.SampleOs);
        logs.ShouldNotContain(PairingTestHost.SampleVersion);
    }
}
