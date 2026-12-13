using System.Net;
using GameOver.Host.IntegrationTests.Identity.Parents;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

public sealed class DeviceTokenTests
{
    private Guid _deviceId;
    private Guid _familyId;
    private DeviceTokenTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private string Subject => FakeMachineIdentityProvider.Subject(_deviceId);

    [OneTimeSetUp]
    public async Task OneTimeSetUp() => _host = await DeviceTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [SetUp]
    public void SetUp()
    {
        _deviceId = Guid.NewGuid();
        _familyId = Guid.NewGuid();
        _host.ClearLogs();
    }

    [Test]
    public async Task DeviceOnly_Returns200WithRegistryIds_WhenTokenIsValid()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.UseToken(_host.Issuer.IssueDevice(Subject, _familyId));

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);
        var body = await response.Content.ReadFromJsonAsync<DeviceTestResponse>(Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(new DeviceTestResponse(_deviceId, _familyId));
    }

    [Test]
    public async Task DeviceOnly_Returns401_WhenSubjectIsUnknown()
    {
        // Arrange
        _host.UseToken(_host.Issuer.IssueDevice(Subject, _familyId));

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task DeviceOnly_Returns401_WhenIdentityIsDeactivatedAfterFirstRequest()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.UseToken(_host.Issuer.IssueDevice(Subject, _familyId));
        using var first = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _host.Unpair(_deviceId);

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task DeviceOnly_Returns401_WhenFamilyDiffers()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.UseToken(_host.Issuer.IssueDevice(Subject, Guid.NewGuid()));

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [TestCaseSource(nameof(Problems))]
    public async Task DeviceOnly_Returns401_WhenTokenIsInvalid(DeviceTokenProblem problem)
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.UseToken(Issue(problem));

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task DeviceOnly_ReturnsIdenticalRefusals_WhenRegistryRefuses()
    {
        // Arrange
        var unknown = await Refusal(Guid.NewGuid(), RegistryState.Unknown, _familyId);
        var deactivated = await Refusal(Guid.NewGuid(), RegistryState.Deactivated, _familyId);
        var mismatch = await Refusal(Guid.NewGuid(), RegistryState.Active, Guid.NewGuid());

        // Assert
        unknown.Status.ShouldBe(HttpStatusCode.Unauthorized);
        unknown.Challenge.ShouldBe("Bearer error=\"invalid_token\"");
        ShouldMatch(deactivated, unknown);
        ShouldMatch(mismatch, unknown);
    }

    [TestCase("gameover_device_id")]
    [TestCase("GAMEOVER_DEVICE_ID")]
    [TestCase("gameover_device_family_id")]
    [TestCase("GAMEOVER_DEVICE_FAMILY_ID")]
    public async Task DeviceOnly_ReturnsRegistryIds_WhenTokenForgesInternalClaims(string claimType)
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.UseToken(
            _host.Issuer.IssueDevice(Subject, _familyId, shape => shape.Claims[claimType] = Guid.NewGuid().ToString())
        );

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);
        var body = await response.Content.ReadFromJsonAsync<DeviceTestResponse>(Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(new DeviceTestResponse(_deviceId, _familyId));
    }

    [TestCase("SUB")]
    [TestCase("Sub")]
    public async Task DeviceOnly_Returns401_WhenTokenHasCaseVariantSubjectBeforeSubject(string variant)
    {
        // Arrange
        var victimId = Guid.NewGuid();
        await _host.Pair(_deviceId, _familyId);
        await _host.Pair(victimId, _familyId);
        _host.UseToken(
            _host.Issuer.IssueDevice(Subject, _familyId, shape =>
                shape.LeadingClaims[variant] = FakeMachineIdentityProvider.Subject(victimId)
            )
        );

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task DeviceOnly_LogsNoTokenValues_WhenUnknownOrShapeIsRefused()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        var unknownSubject = FakeMachineIdentityProvider.Subject(Guid.NewGuid());
        var unknown = _host.Issuer.IssueDevice(unknownSubject, _familyId);
        var shape = _host.Issuer.IssueDevice(Subject, _familyId, s => s.ClientId = "other-client");
        _host.ClearLogs();

        // Act
        await Send(unknown);
        await Send(shape);

        // Assert
        SingleLog(LogLevel.Information, "not the shape");
        _host.ShouldNotLogAny([.. TokenValues(unknown, unknownSubject), .. TokenValues(shape, Subject)]);
        _host.ShouldNotLogAny([_familyId.ToString("D")]);
        _host.Logs().ShouldAllBe(record => record.Level <= LogLevel.Information || IsFramework(record));
    }

    [Test]
    public async Task DeviceOnly_LogsOnlyDeviceId_WhenDeactivatedOrMismatchIsRefused()
    {
        // Arrange
        var otherDevice = Guid.NewGuid();
        var otherFamily = Guid.NewGuid();
        var tokenFamily = Guid.NewGuid();
        var otherSubject = FakeMachineIdentityProvider.Subject(otherDevice);
        await _host.Pair(_deviceId, _familyId);
        await _host.Pair(otherDevice, otherFamily);
        await _host.Unpair(otherDevice);
        var deactivated = _host.Issuer.IssueDevice(otherSubject, otherFamily);
        var mismatch = _host.Issuer.IssueDevice(Subject, tokenFamily);
        _host.ClearLogs();

        // Act
        await Send(deactivated);
        await Send(mismatch);

        // Assert
        SingleLog(LogLevel.Information, "deactivated").Message.ShouldContain(otherDevice.ToString("D"));
        SingleLog(LogLevel.Warning, "differs").Message.ShouldContain(_deviceId.ToString("D"));
        _host.ShouldNotLogAny([.. TokenValues(deactivated, otherSubject), .. TokenValues(mismatch, Subject)]);
        _host.ShouldNotLogAny([otherFamily.ToString("D"), tokenFamily.ToString("D"), _familyId.ToString("D")]);
    }

    [Test]
    public async Task DeviceOnly_LogsFamilyClaimWarning_WhenFamilyClaimIsMalformed()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        var token = Issue(DeviceTokenProblem.MetadataArray);
        _host.ClearLogs();

        // Act
        await Send(token);

        // Assert
        SingleLog(LogLevel.Warning, "family claim");
        _host.ShouldNotLogAny([.. TokenValues(token, Subject), _deviceId.ToString("D"), _familyId.ToString("D")]);
    }

    private static IEnumerable<TestCaseData> Problems() =>
        Enum.GetValues<DeviceTokenProblem>()
            .Select(problem => new TestCaseData(problem).SetArgDisplayNames(problem.ToString()));

    private static bool IsFramework(FakeLogRecord record) => !LogCapture.IsFrom(record, "GameOver.");

    private static string[] TokenValues(string token, string subject) =>
        [token, subject, .. token.Split('.').Where(part => part.Length > 8)];

    private FakeLogRecord SingleLog(LogLevel level, string messagePart) =>
        _host
            .Logs()
            .Single(record =>
                !IsFramework(record)
                && record.Level == level
                && record.Message.Contains(messagePart, StringComparison.Ordinal)
            );

    private async Task Send(string token)
    {
        _host.UseToken(token);
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task ArrangeRegistry(Guid deviceId, RegistryState state)
    {
        if (state is RegistryState.Unknown)
            return;

        await _host.Pair(deviceId, _familyId);
        if (state is RegistryState.Deactivated)
            await _host.Unpair(deviceId);
    }

    private async Task<Refused> Refusal(Guid deviceId, RegistryState state, Guid tokenFamily)
    {
        await ArrangeRegistry(deviceId, state);
        _host.UseToken(_host.Issuer.IssueDevice(FakeMachineIdentityProvider.Subject(deviceId), tokenFamily));
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);
        var challenge = string.Join(',', response.Headers.WwwAuthenticate.Select(value => value.ToString()));
        var body = await response.Content.ReadAsByteArrayAsync(Cancellation);
        return new Refused(response.StatusCode, challenge, Convert.ToBase64String(body));
    }

    private static void ShouldMatch(Refused actual, Refused expected)
    {
        actual.Status.ShouldBe(expected.Status);
        actual.Challenge.ShouldBe(expected.Challenge);
        actual.Body.ShouldBe(expected.Body);
    }

    private string Issue(DeviceTokenProblem problem)
    {
        if (problem is DeviceTokenProblem.RecordedIdTokenShape)
            return _host.Issuer.IssueDeviceIdToken(Subject, _familyId);
        return _host.Issuer.IssueDevice(Subject, _familyId, shape => Apply(shape, problem));
    }

    private void Apply(TokenShape shape, DeviceTokenProblem problem)
    {
        switch (problem)
        {
            case DeviceTokenProblem.MissingFamily:
                shape.Claims.Remove(TestIssuer.MetadataClaim);
                break;
            case DeviceTokenProblem.MetadataArray:
                var entry = TestIssuer.Metadata(_familyId);
                shape.Claims[TestIssuer.MetadataClaim] = new[] { entry, entry };
                break;
            case DeviceTokenProblem.FamilyNotBase64:
                shape.Claims[TestIssuer.MetadataClaim] = new Dictionary<string, string> { ["family_id"] = "%%%" };
                break;
            case DeviceTokenProblem.ClientIdDiffers:
                shape.ClientId = "other-client";
                break;
            case DeviceTokenProblem.ClientIdMissing:
                shape.ClientId = null;
                break;
            case DeviceTokenProblem.AzpIsSubject:
                shape.AuthorizedParty = Subject;
                break;
            case DeviceTokenProblem.ParentClient:
                shape.AuthorizedParty = TestIssuer.ParentClientId;
                break;
            case DeviceTokenProblem.Actor:
                shape.Claims["act"] = new Dictionary<string, string> { ["sub"] = "someone" };
                break;
            case DeviceTokenProblem.MayAct:
                shape.Claims["may_act"] = new Dictionary<string, string> { ["sub"] = "someone" };
                break;
            case DeviceTokenProblem.AtHash:
                shape.Claims["at_hash"] = "hash-value";
                break;
            case DeviceTokenProblem.Nonce:
                shape.Claims["nonce"] = "nonce-value";
                break;
            default:
                ApplyStandard(shape, problem);
                break;
        }
    }

    private static void ApplyStandard(TokenShape shape, DeviceTokenProblem problem)
    {
        switch (problem)
        {
            case DeviceTokenProblem.Issuer:
                shape.Issuer = "https://other-issuer.test";
                break;
            case DeviceTokenProblem.Audience:
                shape.Audience = "other-audience";
                break;
            case DeviceTokenProblem.Expired:
                shape.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-2);
                break;
            case DeviceTokenProblem.NotYetValid:
                shape.NotBefore = DateTimeOffset.UtcNow.AddMinutes(2);
                break;
            case DeviceTokenProblem.NoSignature:
                shape.Signing = TokenSigning.None;
                break;
            case DeviceTokenProblem.Hmac:
                shape.Signing = TokenSigning.Hmac;
                break;
            case DeviceTokenProblem.OtherKey:
                shape.Signing = TokenSigning.OtherRsa;
                break;
            case DeviceTokenProblem.RecordedIdTokenShape:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(problem));
        }
    }

    private sealed record Refused(HttpStatusCode Status, string Challenge, string Body);

    private enum RegistryState
    {
        Unknown,
        Deactivated,
        Active,
    }

    public enum DeviceTokenProblem
    {
        MissingFamily,
        MetadataArray,
        FamilyNotBase64,
        ClientIdDiffers,
        ClientIdMissing,
        AzpIsSubject,
        ParentClient,
        Actor,
        MayAct,
        AtHash,
        Nonce,
        RecordedIdTokenShape,
        Issuer,
        Audience,
        Expired,
        NotYetValid,
        NoSignature,
        Hmac,
        OtherKey,
    }
}
