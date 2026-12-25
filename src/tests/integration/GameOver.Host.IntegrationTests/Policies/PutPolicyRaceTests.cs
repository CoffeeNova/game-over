using System.Net;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Parents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GameOver.Host.IntegrationTests.Policies;

public sealed class PutPolicyRaceTests
{
    private readonly GatedChildDevices _devices = new();
    private ParentTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await ParentTokenTestHost.Create(configure: services =>
            services.Replace(ServiceDescriptor.Singleton<IChildDevices>(_devices))
        );
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PutPolicy_ReturnsPreconditionFailed_WhenSavesRace()
    {
        // Arrange
        var (owner, familyId, childId) = await PolicyApi.CreateChild(_host);
        using var first = await Put(owner, childId, await PolicyApi.ReadTag(_host, owner, childId), 10);
        var tag = await PolicyApi.ReadTag(_host, owner, childId);
        _devices.HoldUntilTwoArrive();

        // Act
        var responses = await Task.WhenAll(Put(owner, childId, tag, 20), Put(owner, childId, tag, 30));

        // Assert
        Statuses(responses).ShouldBe([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed]);
        var versions = await StoredPolicies.Versions(_host.Factory.Services, familyId, childId);
        versions.Count.ShouldBe(2);
    }

    [Test]
    public async Task PutPolicy_ReturnsPreconditionFailed_WhenFirstSavesRace()
    {
        // Arrange
        var (owner, familyId, childId) = await PolicyApi.CreateChild(_host);
        var tag = await PolicyApi.ReadTag(_host, owner, childId);
        _devices.HoldUntilTwoArrive();

        // Act
        var responses = await Task.WhenAll(Put(owner, childId, tag, 20), Put(owner, childId, tag, 30));

        // Assert
        Statuses(responses).ShouldBe([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed]);
        var versions = await StoredPolicies.Versions(_host.Factory.Services, familyId, childId);
        versions.Count.ShouldBe(1);
    }

    [Test]
    public async Task PutPolicy_ReturnsNotFound_WhenChildIsRemovedDuringSave()
    {
        // Arrange
        var child = await PolicyApi.CreateChild(_host);
        var tag = await PolicyApi.ReadTag(_host, child.Owner, child.ChildId);
        _devices.RunBeforeNextList(() => RemoveChild(child));

        // Act
        using var response = await Put(child.Owner, child.ChildId, tag, 20);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var policy = await StoredPolicies.Find(_host.Factory.Services, child.FamilyId, child.ChildId);
        policy.ShouldBeNull();
        var versions = await StoredPolicies.Versions(_host.Factory.Services, child.FamilyId, child.ChildId);
        versions.ShouldBeEmpty();
    }

    private static HttpStatusCode[] Statuses(HttpResponseMessage[] responses)
    {
        var statuses = responses.Select(response => response.StatusCode).Order().ToArray();
        foreach (var response in responses)
            response.Dispose();
        return statuses;
    }

    private async Task RemoveChild(PolicyChild child)
    {
        var path = $"{FamilyApi.FamiliesPath}/{child.FamilyId}/children/{child.ChildId}";
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Delete, path), child.Owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private Task<HttpResponseMessage> Put(TestParent owner, Guid childId, string tag, int minutes) =>
        _host.Send(PolicyApi.Put(childId, tag, PolicyApi.Body(minutes)), owner.Token);

    // A child without a PC. The PCs are listed after the policy is loaded, so two saves held here both passed the load.
    private sealed class GatedChildDevices : IChildDevices
    {
        private TaskCompletionSource? _bothArrived;
        private Func<Task>? _beforeNextList;
        private int _arrived;

        public void HoldUntilTwoArrive()
        {
            _arrived = 0;
            _bothArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void RunBeforeNextList(Func<Task> action) => _beforeNextList = action;

        public async Task<IReadOnlyList<Guid>> List(Guid familyId, Guid childId, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _beforeNextList, null) is { } action)
                await action();
            if (_bothArrived is { } gate)
            {
                if (Interlocked.Increment(ref _arrived) == 2)
                    gate.SetResult();
                await gate.Task.WaitAsync(cancellationToken);
            }

            return [];
        }
    }
}
