using System.Collections.Concurrent;
using System.Net;
using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Domain.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Parents;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Families;

public sealed class OutboxRetryTests
{
    private static readonly TimeSpan _retryAge = TimeSpan.FromMinutes(10);
    private readonly HandlerSwitch _switch = new();
    private readonly ConcurrentQueue<ChildProfileRemoved> _handled = new();
    private ParentTokenTestHost _host = null!;
    private int _nextSid;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await ParentTokenTestHost.Create(configure: services =>
            services
                .AddSingleton(_switch)
                .AddSingleton(_handled)
                .AddIntegrationEventHandler<ChildProfileRemoved, RecordingChildProfileRemovedHandler>()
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
        _switch.FailingFamilyId = familyId;

        // Act
        using var response = await DeleteChild(owner, familyId, child.Id);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var failedAttempts = await StoredOutbox.FailedAttempts(ConnectionString, familyId);
        failedAttempts.ShouldBe(1);
    }

    [Test]
    public async Task Run_DeliversEvent_WhenHandlerWorksAgain()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var child = await FamilyApi.CreateChild(_host, owner, familyId);
        _switch.FailingFamilyId = familyId;
        using var response = await DeleteChild(owner, familyId, child.Id);
        _switch.FailingFamilyId = null;
        await StoredOutbox.MakeOlder(ConnectionString, familyId, _retryAge);

        // Act
        await RunRetry();

        // Assert
        // Once after the commit and once from the job.
        _handled.Count(handled => handled == new ChildProfileRemoved(familyId, child.Id)).ShouldBe(2);
        await AssertDelivered(familyId);
    }

    [Test]
    public async Task Run_UnmapsAccounts_WhenEventWasStoredButNotDelivered()
    {
        // Arrange
        var childId = Guid.NewGuid();
        var account = await SaveMappedAccountInNewFamily(childId);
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
        var account = await SaveMappedAccountInNewFamily(childId);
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
        var own = await SaveMappedAccountInNewFamily(childId);
        var foreign = await SaveMappedAccountInNewFamily(childId);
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

    private Task<HttpResponseMessage> DeleteChild(TestParent owner, Guid familyId, Guid childId) =>
        _host.Send(
            new HttpRequestMessage(HttpMethod.Delete, $"{FamilyApi.FamiliesPath}/{familyId}/children/{childId}"),
            owner.Token
        );

    private Task<CleanupJobResult> RunRetry() => CleanupJobs.Run(_host.Factory.Services, "families-outbox");

    private Task StoreEvent(Guid familyId, Guid childId) =>
        StoredOutbox.Add(ConnectionString, familyId, childId, DateTimeOffset.UtcNow - _retryAge);

    private async Task AssertDelivered(Guid familyId)
    {
        var undelivered = await StoredOutbox.Count(ConnectionString, "families", familyId);
        undelivered.ShouldBe(0);
    }

    private async Task<DeviceAccount> SaveMappedAccountInNewFamily(Guid childId)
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
    }

    private sealed class SwitchableChildProfileRemovedHandler : IIntegrationEventHandler<ChildProfileRemoved>
    {
        private readonly HandlerSwitch _switch;

        public SwitchableChildProfileRemovedHandler(HandlerSwitch handlerSwitch)
        {
            _switch = handlerSwitch;
        }

        public Task Handle(ChildProfileRemoved integrationEvent, CancellationToken cancellationToken) =>
            integrationEvent.FamilyId == _switch.FailingFamilyId
                ? throw new InvalidOperationException("Handler failure requested by the test.")
                : Task.CompletedTask;
    }
}
