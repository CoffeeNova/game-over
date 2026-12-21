using System.Net;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Shared.Contracts.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ConfirmPairingTests
{
    private PairingTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp() => _host = PairingApi.UseVerifiedParents(await PairingTestHost.Create());

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostPairings_ReturnsCreatedDevice_WhenCodeIsValid()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);

        // Act
        using var response = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location.ShouldBeNull();
        var device = await FamilyApi.Read<DeviceResponse>(response);
        device.Name.ShouldBe(PairingApi.DeviceName);
        device.Platform.ShouldBe("Windows");
        device.OsVersion.ShouldBe(PairingTestHost.SampleOs);
        device.ClientVersion.ShouldBe(PairingTestHost.SampleVersion);
        (await PairingApi.PollStatus(_host, pairing.Id)).ShouldBe("paired");
        await AssertDeviceTokenReadsDevice(device.Id, familyId);
    }

    [Test]
    public async Task PostPairings_AcceptsLowerCaseCodeWithSpaces_WhenCodeIsValid()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        var typed = pairing.Code.ToLowerInvariant().Replace("-", " ");

        // Act
        using var response = await PairingApi.Confirm(_host, owner, familyId, typed);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Test]
    public async Task PostPairings_ReturnsCodeError_WhenCodeIsUnknown()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);

        // Act
        using var response = await PairingApi.Confirm(_host, owner, familyId, PairingApi.UnknownCode);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PairingApi.UserCodeErrors(response)).ShouldBe([PairingApi.CodeErrorText]);
    }

    [Test]
    public async Task PostPairings_ReturnsValidationProblem_WhenNameIsEmpty()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);

        // Act
        using var response = await PairingApi.Confirm(_host, owner, familyId, pairing.Code, name: string.Empty);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await PairingApi.ReadJson(response);
        body["errors"]!
            .AsObject()
            .Select(error => error.Key)
            .ShouldContain(key => key.Equals("name", StringComparison.OrdinalIgnoreCase));
        (await PairingApi.PollStatus(_host, pairing.Id)).ShouldBe("pending");
    }

    [Test]
    public async Task PostPairings_ReturnsValidationProblem_WhenNameHasInvisibleCharacter()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);

        // Act
        using var response = await PairingApi.Confirm(_host, owner, familyId, pairing.Code, name: "PC​");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await PairingApi.ReadJson(response);
        body["errors"]!["name"].ShouldNotBeNull();
        (await PairingApi.Stored(_host, pairing.Id)).DeviceId.ShouldBeNull();
    }

    [Test]
    public async Task PostPairings_ReturnsServiceUnavailable_WhenProviderFails()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        PairingApi.Provider(_host).FailNextCreates = 1;

        // Act
        using var failed = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);
        using var retried = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);

        // Assert
        failed.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var body = await failed.Content.ReadAsStringAsync(Cancellation);
        var stored = await PairingApi.Stored(_host, pairing.Id);
        var deviceId = stored.DeviceId.ShouldNotBeNull();
        body.ShouldNotContain(deviceId.ToString("D"));
        body.ShouldNotContain(deviceId.ToString("N"));
        (await PairingApi.ReadJson(failed))["remainingAttempts"]!.GetValue<int>().ShouldBe(2);
        retried.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await FamilyApi.Read<DeviceResponse>(retried)).Id.ShouldBe(deviceId);
    }

    [Test]
    public async Task PostPairings_ReturnsCodeError_WhenOtherParentOfSameFamilyRetries()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var other = await _host.CreateMemberParent(familyId);
        var pairing = await PairingApi.Start(_host);
        PairingApi.Provider(_host).FailNextCreates = 1;
        using var failed = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);

        // Act
        using var response = await PairingApi.Confirm(_host, other, familyId, pairing.Code);

        // Assert
        failed.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PairingApi.UserCodeErrors(response)).ShouldBe([PairingApi.CodeErrorText]);
    }

    [Test]
    public async Task PostPairings_ReturnsExpiredPoll_WhenAttemptsAreUsedUp()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        PairingApi.Provider(_host).FailNextCreates = 3;

        // Act
        var remaining = new List<int>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);
            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            remaining.Add((await PairingApi.ReadJson(response))["remainingAttempts"]!.GetValue<int>());
        }

        using var next = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);

        // Assert
        remaining.ShouldBe([2, 1, 0]);
        next.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PairingApi.PollStatus(_host, pairing.Id)).ShouldBe("expired");
        (await PairingApi.Stored(_host, pairing.Id)).IsAbandoned.ShouldBeTrue();
    }

    [Test]
    public async Task PostPairings_ReturnsSameDevice_WhenSameParentRepeatsAfterSuccess()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        using var first = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);

        // Act
        using var second = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);

        // Assert
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        var firstDevice = await FamilyApi.Read<DeviceResponse>(first);
        (await FamilyApi.Read<DeviceResponse>(second)).Id.ShouldBe(firstDevice.Id);
        (await PairingApi.CountDevices(_host, familyId)).ShouldBe(1);
    }

    [Test]
    public async Task PostPairings_ReturnsNotFound_WhenParentWasRemovedFromFamily()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var member = await _host.CreateMemberParent(familyId);
        var pairing = await PairingApi.Start(_host);
        using var first = await PairingApi.Confirm(_host, member, familyId, pairing.Code);
        await FamilyMemberDatabase.Remove(_host.Database.ConnectionString, familyId, member.ParentId, Cancellation);

        // Act
        using var second = await PairingApi.Confirm(_host, member, familyId, pairing.Code);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        owner.ShouldNotBeNull();
    }

    [Test]
    public async Task PostPairings_ReturnsCodeError_WhenDeviceIdentityWasDeactivated()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        using var first = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);
        await _host.Unpair((await FamilyApi.Read<DeviceResponse>(first)).Id);

        // Act
        using var second = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);

        // Assert
        second.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task PostPairings_CreatesOneDevice_WhenSameParentSubmitsTwiceConcurrently()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        var provider = PairingApi.Provider(_host);
        var createsBefore = provider.CreateCalls;

        // Act
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 2).Select(_ => PairingApi.Confirm(_host, owner, familyId, pairing.Code))
        );

        // Assert
        try
        {
            responses.ShouldAllBe(response => response.StatusCode != HttpStatusCode.InternalServerError);
            responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBeGreaterThanOrEqualTo(1);
            (await PairingApi.CountDevices(_host, familyId)).ShouldBe(1);
            (provider.CreateCalls - createsBefore).ShouldBe(1);
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    [Test]
    public async Task PostPairings_AbandonsClaim_WhenCompletionConflictsWithoutAttemptsLeft()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        var provider = PairingApi.Provider(_host);
        provider.FailNextCreates = 2;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var failed = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);
            failed.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        }

        provider.BeforeCreate = _ =>
            PairingApi.Execute(
                _host,
                "UPDATE devices.pairings SET completion_attempts = completion_attempts WHERE id = @id",
                pairing.Id
            );

        // Act
        using var response = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);
        provider.BeforeCreate = null;

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await PairingApi.ReadJson(response))["remainingAttempts"]!.GetValue<int>().ShouldBe(0);
        var stored = await PairingApi.Stored(_host, pairing.Id);
        stored.IsAbandoned.ShouldBeTrue();
        stored.DeviceRows.ShouldBe(0);
    }

    [Test]
    public async Task PostPairings_ReturnsNotFound_WhenFamilyBelongsToOtherParent()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);

        // Act / Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => PairingApi.ConfirmRequest(familyId, pairing.Code));
        (await PairingApi.PollStatus(_host, pairing.Id)).ShouldBe("pending");
    }

    [Test]
    public async Task PostPairings_ReturnsUnauthorized_WhenTokenIsMissing()
    {
        // Act
        using var response = await _host.Client.SendAsync(
            PairingApi.ConfirmRequest(Guid.NewGuid(), PairingApi.UnknownCode),
            Cancellation
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PostPairings_ReturnsUnauthorized_WhenCalledByDevice()
    {
        // Arrange
        var device = await _host.CreateDevice(Guid.NewGuid());

        // Act
        using var response = await _host.Send(
            PairingApi.ConfirmRequest(Guid.NewGuid(), PairingApi.UnknownCode),
            device.Token
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PostPairings_ReturnsPayloadTooLarge_WhenBodyExceedsLimit()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var request = PairingApi.ConfirmRequest(familyId, PairingApi.UnknownCode);
        request.Content = new StringContent(
            $$"""{"familyId":"{{familyId}}","userCode":"{{PairingApi.UnknownCode}}","name":"{{new string('a', 9000)}}"}""",
            System.Text.Encoding.UTF8,
            "application/json"
        );

        // Act
        using var response = await _host.Send(request, owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Test]
    public async Task PostPairings_LogsNoPersonalData_WhenConfirming()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var pairing = await PairingApi.Start(_host);
        var provider = PairingApi.Provider(_host);
        _host.ClearLogs();

        // Act
        provider.FailNextCreates = 3;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var failed = await PairingApi.Confirm(_host, owner, familyId, pairing.Code);
        }

        // Assert
        var logs = string.Join('\n', _host.LogTexts());
        logs.ShouldNotBeEmpty();
        foreach (var secret in new[] { pairing.Code, pairing.Code.Replace("-", string.Empty), PairingApi.DeviceName })
            logs.ShouldNotContain(secret);
        logs.ShouldNotContain(_host.PublicKey);
        logs.ShouldNotContain(PairingTestHost.SampleOs);
        logs.ShouldNotContain(PairingTestHost.SampleVersion);
    }

    private async Task AssertDeviceTokenReadsDevice(Guid deviceId, Guid familyId)
    {
        var token = _host.Issuer.IssueDevice(FakeMachineIdentityProvider.Subject(deviceId), familyId);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/devices/me");
        using var response = await _host.Send(request, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await FamilyApi.Read<DeviceResponse>(response)).Id.ShouldBe(deviceId);
    }
}
