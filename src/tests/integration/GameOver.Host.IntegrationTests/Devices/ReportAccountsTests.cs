using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Domain.Accounts;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity.Devices;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ReportAccountsTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private const string OtherSid = "S-1-5-21-1-2-3-1002";
    private const string ThirdSid = "S-1-5-21-1-2-3-1003";
    private const string Name = "PrivateName 815";
    private const int BodyLimit = 131072;

    private DeviceTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp() => _host = await DeviceTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PutAccounts_StoresAndReplacesList_WhenRequestIsValid()
    {
        // Arrange
        var device = await Register();
        using var first = await Report(device.Token, AccountApi.Account(Sid), AccountApi.Account(OtherSid));

        // Act
        using var second = await Report(
            device.Token,
            AccountApi.Account(Sid, "Misha", isAdmin: true),
            AccountApi.Account(ThirdSid)
        );

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var rows = await Rows(device.FamilyId, device.DeviceId);
        rows.Count.ShouldBe(3);
        var updated = rows.Single(row => row.Sid == Sid);
        updated.DisplayName.ShouldBe("Misha");
        updated.IsAdmin.ShouldBeTrue();
        rows.Single(row => row.Sid == OtherSid).RemovedAt.ShouldNotBeNull();
        rows.Single(row => row.Sid == ThirdSid).RemovedAt.ShouldBeNull();
    }

    [TestCase("""{"accounts":[]}""")]
    [TestCase("""{"accounts":[null]}""")]
    [TestCase("""{"accounts":[{"sid":"S-1-5-21-1-2-3-1001","displayName":"Masha"}]}""")]
    [TestCase(
        """{"accounts":[{"sid":"S-1-5-21-1-2-3-1002","isAdmin":false},{"sid":"S-1-5-21-1-2-3-1002","isAdmin":false}]}"""
    )]
    public async Task PutAccounts_ReturnsBadRequest_WhenListIsInvalid(string body)
    {
        // Arrange
        var device = await Register();
        using var stored = await Report(device.Token, AccountApi.Account(Sid, Name));

        // Act
        using var response = await _host.Send(Put(body), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        text.ShouldNotContain("S-1-");
        var rows = await Rows(device.FamilyId, device.DeviceId);
        rows.ShouldHaveSingleItem().RemovedAt.ShouldBeNull();
    }

    [Test]
    public async Task PutAccounts_ReturnsNotFound_WhenDeviceRowIsMissing()
    {
        // Act
        var report = () =>
            _host.AssertNotFoundForOtherFamilyDevice(() => AccountApi.ReportRequest(AccountApi.Account(Sid)));

        // Assert
        await report();
    }

    [Test]
    public async Task PutAccounts_ReturnsUnauthorized_WhenCallerIsParent()
    {
        // Arrange
        var parent = await _host.CreateParent();

        // Act
        using var response = await Report(parent.Token, AccountApi.Account(Sid));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PutAccounts_ReturnsUnauthorized_WhenNoToken()
    {
        // Arrange
        using var request = AccountApi.ReportRequest(AccountApi.Account(Sid));

        // Act
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PutAccounts_ReturnsPayloadTooLarge_WhenBodyExceedsLimit()
    {
        // Arrange
        await using var host = await PairingTestHost.Create();
        var device = await RegisteredDevices.Register(host, Guid.NewGuid());
        var body =
            $$"""{"accounts":[{"sid":"{{Sid}}","displayName":"{{new string('a', BodyLimit)}}","isAdmin":false}]}""";

        // Act
        using var response = await host.Send(Put(body), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Test]
    public async Task PutAccounts_AcceptsLongestList_WhenNamesAreEscaped()
    {
        // Arrange
        await using var host = await PairingTestHost.Create();
        var device = await RegisteredDevices.Register(host, Guid.NewGuid());
        var name = string.Concat(Enumerable.Repeat("\\u0416", 256));
        var accounts = Enumerable
            .Range(0, 50)
            .Select(index => $$"""{"sid":"S-1-5-21-1-2-3-{{index}}","displayName":"{{name}}","isAdmin":false}""");
        var body = $$"""{"accounts":[{{string.Join(',', accounts)}}]}""";

        // Act
        using var response = await host.Send(Put(body), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task PutAccounts_ReturnsTooManyRequests_WhenDeviceExceedsLimit()
    {
        // Arrange
        var first = await Register();
        var second = await Register();
        for (var index = 0; index < 6; index++)
        {
            using var accepted = await Report(first.Token, AccountApi.Account(Sid));
            accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        // Act
        using var rejected = await Report(first.Token, AccountApi.Account(Sid));
        using var other = await Report(second.Token, AccountApi.Account(Sid));
        var client = new HttpRequestMessage(HttpMethod.Put, "/api/v1/devices/me/client")
        {
            Content = JsonContent.Create(new { osVersion = "Windows 11", clientVersion = "1.0" }),
        };
        using var versions = await _host.Send(client, first.Token);

        // Assert
        PairingTestHost.AssertRateLimit(rejected);
        other.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        versions.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task PutAccounts_DoesNotChangeOtherDevice_WhenSameFamily()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var first = await RegisteredDevices.Register(_host, familyId);
        var second = await RegisteredDevices.Register(_host, familyId);
        using var stored = await Report(second.Token, AccountApi.Account(Sid, "Misha"));

        // Act
        using var response = await Report(first.Token, AccountApi.Account(Sid), AccountApi.Account(OtherSid));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var rows = await Rows(familyId, second.DeviceId);
        rows.ShouldHaveSingleItem().DisplayName.ShouldBe("Misha");
    }

    [Test]
    public async Task PutAccounts_WaitsForOverlappingReport_WhenDeviceIsLocked()
    {
        // Arrange
        var device = await Register();
        var other = await StoredAccounts.Lock(_host.Factory.Services, device.FamilyId, device.DeviceId);

        // Act
        var report = Report(device.Token, AccountApi.Account(Sid));
        var first = await Task.WhenAny(report, Task.Delay(TimeSpan.FromSeconds(2), Cancellation));
        await other.DisposeAsync();
        using var response = await report;

        // Assert
        first.ShouldNotBe(report);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task PutAccounts_LogsNoPersonalData_WhenListIsAcceptedOrRefused()
    {
        // Arrange
        var device = await Register();
        _host.ClearLogs();

        // Act
        using var accepted = await Report(device.Token, AccountApi.Account(Sid, Name));
        using var refused = await Report(device.Token, AccountApi.Account(Sid, Name), AccountApi.Account(Sid, Name));

        // Assert
        accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        _host.ShouldNotLogAny([Sid, Name]);
        _host.LogTexts().ShouldContain(text => text.Contains(device.DeviceId.ToString(), StringComparison.Ordinal));
    }

    // A repository that hides the stored accounts forces a unique violation: a database error that carries a row must
    // not reach the logs.
    [Test]
    public async Task PutAccounts_LogsNoPersonalData_WhenUniqueIndexRefusesRow()
    {
        // Arrange
        await using var host = await DeviceTokenTestHost.Create(HideStoredAccounts);
        var familyId = Guid.NewGuid();
        var device = await RegisteredDevices.Register(host, familyId);
        using var stored = await AccountApi.Report(host, device.Token, AccountApi.Account(Sid, Name));
        host.ClearLogs();

        // Act
        using var response = await AccountApi.Report(host, device.Token, AccountApi.Account(Sid, Name));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        body.ShouldNotContain(Sid);
        body.ShouldNotContain(Name);
        host.ShouldNotLogAny([Sid, Name]);
        var rows = await StoredAccounts.List(host.Factory.Services, familyId, device.DeviceId);
        rows.Count.ShouldBe(1);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static void HideStoredAccounts(IServiceCollection services)
    {
        var registration = services.Last(service => service.ServiceType == typeof(IRepository<DeviceAccount>));
        var implementation = registration.ImplementationType.ShouldNotBeNull();
        services.AddScoped<IRepository<DeviceAccount>>(provider => new BlindRepository(
            (IRepository<DeviceAccount>)ActivatorUtilities.CreateInstance(provider, implementation)
        ));
    }

    private static HttpRequestMessage Put(string body) =>
        new(HttpMethod.Put, AccountApi.ReportPath)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private Task<(Guid DeviceId, Guid FamilyId, string Token)> Register() =>
        RegisteredDevices.Register(_host, Guid.NewGuid());

    private Task<HttpResponseMessage> Report(string token, params JsonNode?[] accounts) =>
        AccountApi.Report(_host, token, accounts);

    private Task<IReadOnlyList<DeviceAccount>> Rows(Guid familyId, Guid deviceId) =>
        StoredAccounts.List(_host.Factory.Services, familyId, deviceId);

    private sealed class BlindRepository : IRepository<DeviceAccount>
    {
        private readonly IRepository<DeviceAccount> _inner;

        public BlindRepository(IRepository<DeviceAccount> inner)
        {
            _inner = inner;
        }

        public Task<DeviceAccount?> GetById(Guid id, CancellationToken cancellationToken) =>
            _inner.GetById(id, cancellationToken);

        public Task<DeviceAccount?> FirstOrDefault(
            ISpecification<DeviceAccount> specification,
            CancellationToken cancellationToken
        ) => _inner.FirstOrDefault(specification, cancellationToken);

        public Task<IReadOnlyList<DeviceAccount>> List(
            ISpecification<DeviceAccount> specification,
            CancellationToken cancellationToken
        ) => Task.FromResult<IReadOnlyList<DeviceAccount>>([]);

        public Task<bool> Any(ISpecification<DeviceAccount> specification, CancellationToken cancellationToken) =>
            _inner.Any(specification, cancellationToken);

        public Task<int> Count(ISpecification<DeviceAccount> specification, CancellationToken cancellationToken) =>
            _inner.Count(specification, cancellationToken);

        public void Add(DeviceAccount aggregate) => _inner.Add(aggregate);

        public void Remove(DeviceAccount aggregate) => _inner.Remove(aggregate);
    }
}
