using System.Net;
using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Identity.Application.Devices.Specifications;
using GameOver.Identity.Domain.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

public sealed class DeviceTokenTests
{
    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly Guid _familyId = Guid.NewGuid();
    private DeviceTokenTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private string Subject => $"machine-{_deviceId:N}";

    [SetUp]
    public async Task SetUp() => _host = await DeviceTokenTestHost.Create();

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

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
    public async Task Refusals_AreIdentical_WhenRegistryRefuses()
    {
        // Arrange
        var unknown = await Refusal(Guid.NewGuid(), pair: false, deactivate: false, tokenFamily: _familyId);
        var deactivated = await Refusal(Guid.NewGuid(), pair: true, deactivate: true, tokenFamily: _familyId);
        var mismatch = await Refusal(Guid.NewGuid(), pair: true, deactivate: false, tokenFamily: Guid.NewGuid());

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

    [Test]
    public async Task DeviceOnly_Returns500_WhenProviderMetadataIsUnavailable()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.Issuer.DiscoveryStatus = HttpStatusCode.ServiceUnavailable;
        _host.UseToken(_host.Issuer.IssueDevice(Subject, _familyId));

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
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
                shape.LeadingClaims[variant] = $"machine-{victimId:N}"
            )
        );

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task DeviceOnly_Returns500_WhenRegistryQueryThrows()
    {
        // Arrange
        await using var host = await DeviceTokenTestHost.Create(services =>
            services.Replace(ServiceDescriptor.Scoped(_ => FailingRegistry()))
        );
        await host.Pair(_deviceId, _familyId);
        host.UseToken(host.Issuer.IssueDevice(Subject, _familyId));

        // Act
        using var response = await host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Test]
    public async Task Logs_ContainNoTokenValues_WhenUnknownOrShapeIsRefused()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        var unknownSubject = $"machine-{Guid.NewGuid():N}";
        var unknown = _host.Issuer.IssueDevice(unknownSubject, _familyId);
        var shape = _host.Issuer.IssueDevice(Subject, _familyId, s => s.ClientId = "other-client");
        _host.ClearLogs();

        // Act
        await Send(unknown);
        await Send(shape);

        // Assert
        var texts = string.Join('\n', _host.LogTexts());
        texts.ShouldNotContain(_familyId.ToString("D"));
        _host
            .Logs()
            .Count(record =>
                !IsFramework(record) && record.Level == LogLevel.Information && record.Message.Contains("not the shape")
            )
            .ShouldBe(1);
        TokenValues(unknown, unknownSubject).ShouldAllBe(value => !texts.Contains(value, StringComparison.Ordinal));
        TokenValues(shape, Subject).ShouldAllBe(value => !texts.Contains(value, StringComparison.Ordinal));
        _host.Logs().ShouldAllBe(record => record.Level <= LogLevel.Information || IsFramework(record));
    }

    [Test]
    public async Task Logs_ContainOnlyDeviceId_WhenDeactivatedOrMismatchIsRefused()
    {
        // Arrange
        var otherDevice = Guid.NewGuid();
        var otherFamily = Guid.NewGuid();
        var tokenFamily = Guid.NewGuid();
        await _host.Pair(_deviceId, _familyId);
        await _host.Pair(otherDevice, otherFamily);
        await _host.Unpair(otherDevice);
        var deactivated = _host.Issuer.IssueDevice($"machine-{otherDevice:N}", otherFamily);
        var mismatch = _host.Issuer.IssueDevice(Subject, tokenFamily);
        _host.ClearLogs();

        // Act
        await Send(deactivated);
        await Send(mismatch);

        // Assert
        var deactivatedLog = Single(LogLevel.Information, "deactivated");
        var mismatchLog = Single(LogLevel.Warning, "differs");
        deactivatedLog.Message.ShouldContain(otherDevice.ToString("D"));
        mismatchLog.Message.ShouldContain(_deviceId.ToString("D"));
        var texts = string.Join('\n', _host.LogTexts());
        string[] forbidden =
        [
            .. TokenValues(deactivated, $"machine-{otherDevice:N}"),
            .. TokenValues(mismatch, Subject),
            otherFamily.ToString("D"),
            tokenFamily.ToString("D"),
            _familyId.ToString("D"),
        ];
        forbidden.ShouldAllBe(value => !texts.Contains(value, StringComparison.Ordinal));
    }

    [Test]
    public async Task Logs_ContainFamilyClaimWarning_WhenFamilyClaimIsMalformed()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        var token = Issue(DeviceTokenProblem.MetadataArray);
        _host.ClearLogs();

        // Act
        await Send(token);

        // Assert
        Single(LogLevel.Warning, "family claim");
        var texts = string.Join('\n', _host.LogTexts());
        string[] forbidden = [.. TokenValues(token, Subject), _deviceId.ToString("D"), _familyId.ToString("D")];
        forbidden.ShouldAllBe(value => !texts.Contains(value, StringComparison.Ordinal));
    }

    private static IEnumerable<TestCaseData> Problems() =>
        Enum.GetValues<DeviceTokenProblem>()
            .Select(problem => new TestCaseData(problem).SetArgDisplayNames(problem.ToString()));

    private static IReadRepository<DeviceIdentity> FailingRegistry()
    {
        var registry = Substitute.For<IReadRepository<DeviceIdentity>>();
        registry
            .FirstOrDefault(Arg.Any<ISpecification<DeviceIdentity, RegisteredDevice>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<RegisteredDevice?>(new InvalidOperationException("Registry is down.")));
        return registry;
    }

    private static bool IsFramework(FakeLogRecord record) => !LogCapture.IsFrom(record, "GameOver.");

    private static string[] TokenValues(string token, string subject) =>
        [token, subject, .. token.Split('.').Where(part => part.Length > 8)];

    private FakeLogRecord Single(LogLevel level, string messagePart) =>
        _host
            .Logs()
            .Single(record => record.Level == level && record.Message.Contains(messagePart, StringComparison.Ordinal));

    private async Task Send(string token)
    {
        _host.UseToken(token);
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<Refused> Refusal(Guid deviceId, bool pair, bool deactivate, Guid tokenFamily)
    {
        if (pair)
            await _host.Pair(deviceId, _familyId);
        if (deactivate)
            await _host.Unpair(deviceId);
        _host.UseToken(_host.Issuer.IssueDevice($"machine-{deviceId:N}", tokenFamily));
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
