using System.Net;
using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.Devices.Domain.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Identity.Parents;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Families;

public sealed class OutboxRetryTests
{
    private static readonly TimeSpan _retryAge = TimeSpan.FromMinutes(10);
    private readonly HandlerSwitch _switch = new();
    private ParentTokenTestHost _host = null!;
    private int _nextSid;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await ParentTokenTestHost.Create(configure: services =>
            services
                .AddSingleton(_switch)
                .AddIntegrationEventHandler<ChildProfileRemoved, SwitchableChildProfileRemovedHandler>()
        );
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task DeleteChild_ReturnsNoContentAndKeepsEvent_WhenHandlerFails()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var child = await FamilyApi.CreateChild(_host, owner, familyId);
        var path = $"{FamilyApi.FamiliesPath}/{familyId}/children/{child.Id}";
        _switch.FailingFamilyId = familyId;

        // Act
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Delete, path), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var failedAttempts = await StoredOutbox.FailedAttempts(ConnectionString, familyId);
        failedAttempts.ShouldBe(1);
        _switch.FailingFamilyId = null;
        await StoredOutbox.MakeOlder(ConnectionString, familyId, _retryAge);
        await RunRetry();
        _switch.Handled.ShouldContain(new ChildProfileRemoved(familyId, child.Id));
        await AssertDelivered(familyId);
    }

    [Test]
    public async Task Run_UnmapsAccounts_WhenEventWasStoredButNotDelivered()
    {
        // Arrange
        var childId = Guid.NewGuid();
        var account = await SaveMappedAccount(childId);
        await StoreEvent(account.FamilyId, childId);

        // Act
        await RunRetry();

        // Assert
        var stored = await Stored(account);
        stored.ChildId.ShouldBeNull();
        await AssertDelivered(account.FamilyId);
    }

    [Test]
    public async Task Run_ChangesNothing_WhenEventIsDeliveredTwice()
    {
        // Arrange
        var childId = Guid.NewGuid();
        var account = await SaveMappedAccount(childId);
        await StoreEvent(account.FamilyId, childId);
        await RunRetry();
        var afterFirst = await Stored(account);
        await StoreEvent(account.FamilyId, childId);

        // Act
        await RunRetry();

        // Assert
        var afterSecond = await Stored(account);
        afterSecond.ShouldBeEquivalentTo(afterFirst);
        await AssertDelivered(account.FamilyId);
    }

    [Test]
    public async Task Run_LeavesOtherFamilyMapped_WhenItsAccountHasSameChildId()
    {
        // Arrange
        var childId = Guid.NewGuid();
        var own = await SaveMappedAccount(childId);
        var foreign = await SaveMappedAccount(childId);
        await StoreEvent(own.FamilyId, childId);

        // Act
        await RunRetry();

        // Assert
        var storedOwn = await Stored(own);
        var storedForeign = await Stored(foreign);
        storedOwn.ChildId.ShouldBeNull();
        storedForeign.ChildId.ShouldBe(childId);
    }

    private string ConnectionString => _host.Database.ConnectionString;

    private Task RunRetry() => CleanupJobs.Run(_host.Factory.Services, "families-outbox");

    private Task StoreEvent(Guid familyId, Guid childId) =>
        StoredOutbox.Add(ConnectionString, familyId, childId, DateTimeOffset.UtcNow - _retryAge);

    private async Task AssertDelivered(Guid familyId)
    {
        var undelivered = await StoredOutbox.Count(ConnectionString, familyId);
        undelivered.ShouldBe(0);
    }

    // An account in a family of its own.
    private async Task<DeviceAccount> SaveMappedAccount(Guid childId)
    {
        var device = await RegisteredDevices.CreateAndSave(_host.Factory.Services, Guid.NewGuid());
        var account = StoredAccounts.Create(device, $"S-1-5-21-1-2-3-{++_nextSid}");
        account.MapTo(childId);
        await StoredAccounts.Save(_host.Factory.Services, account);
        return account;
    }

    private async Task<DeviceAccount> Stored(DeviceAccount account)
    {
        var accounts = await StoredAccounts.List(_host.Factory.Services, account.FamilyId, account.DeviceId);
        return accounts.ShouldHaveSingleItem();
    }

    private sealed class HandlerSwitch
    {
        public Guid? FailingFamilyId { get; set; }

        public List<ChildProfileRemoved> Handled { get; } = [];
    }

    private sealed class SwitchableChildProfileRemovedHandler : IIntegrationEventHandler<ChildProfileRemoved>
    {
        private readonly HandlerSwitch _switch;

        public SwitchableChildProfileRemovedHandler(HandlerSwitch handlerSwitch)
        {
            _switch = handlerSwitch;
        }

        public Task Handle(ChildProfileRemoved integrationEvent, CancellationToken cancellationToken)
        {
            if (integrationEvent.FamilyId == _switch.FailingFamilyId)
                throw new InvalidOperationException("Handler failure requested by the test.");

            _switch.Handled.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }
}
