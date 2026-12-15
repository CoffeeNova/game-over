using System.Collections.Concurrent;
using System.Net;
using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.Families.Contracts.Children;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Shared.Contracts.Families;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Families;

[TestFixture]
public sealed class ChildEndpointsTests
{
    private const string FamiliesPath = "/api/v1/families";
    private const string PrivateName = "Zoltanna";
    private const string PrivateAvatar = "lynx-blue";

    private readonly ConcurrentQueue<ChildProfileRemoved> _removed = new();
    private ParentTokenTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _host = await ParentTokenTestHost.Create(configure: services =>
            services
                .AddSingleton(_removed)
                .AddIntegrationEventHandler<ChildProfileRemoved, RecordingChildProfileRemovedHandler>()
        );
        _host.Issuer.EmailVerified = true;
        _host.Issuer.Email = "child.profile.owner@example.com";
        _host.Issuer.GivenName = "childprofileowner";
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [Test]
    public async Task PostChildren_ReturnsCreated_WhenRequestIsValid()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();

        // Act
        using var response = await _host.Send(PostChild(familyId), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var child = await Read<ChildProfileResponse>(response);
        child.DisplayName.ShouldBe("Anna");
        child.Avatar.ShouldBe("fox");
        response
            .Headers.Location.ShouldNotBeNull()
            .ToString()
            .ShouldBe($"{FamiliesPath}/{familyId}/children/{child.Id}");
    }

    [Test]
    public async Task PostChildren_StoresTrimmedName_WhenNameIsPadded()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();

        // Act
        var child = await CreateChild(owner, familyId, " Anna ");

        // Assert
        child.DisplayName.ShouldBe("Anna");
        var stored = await GetChild(owner, familyId, child.Id);
        stored.DisplayName.ShouldBe("Anna");
    }

    [Test]
    public async Task PostChildren_ReturnsCreatedWithoutAvatar_WhenAvatarIsNull()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();

        // Act
        var child = await CreateChild(owner, familyId, avatar: null);

        // Assert
        child.Avatar.ShouldBeNull();
    }

    [Test]
    public async Task PostChildren_ReturnsCreatedWithoutAvatar_WhenAvatarIsOmitted()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var request = new HttpRequestMessage(HttpMethod.Post, $"{FamiliesPath}/{familyId}/children")
        {
            Content = JsonContent.Create(new { displayName = "Anna" }),
        };

        // Act
        using var response = await _host.Send(request, owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var child = await Read<ChildProfileResponse>(response);
        child.Avatar.ShouldBeNull();
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task PostChildren_ReturnsBadRequest_WhenNameIsInvalid(string name)
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();

        // Act
        using var response = await _host.Send(PostChild(familyId, name), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [TestCase("")]
    [TestCase("Fox")]
    [TestCase("fox cub")]
    [TestCase("fox\n")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task PostChildren_ReturnsBadRequest_WhenAvatarIsInvalid(string avatar)
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();

        // Act
        using var response = await _host.Send(PostChild(familyId, avatar: avatar), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task PostChildren_ReturnsNotFound_WhenFamilyIsUnknown()
    {
        // Arrange
        var (owner, _) = await CreateFamily();

        // Act
        using var response = await _host.Send(PostChild(Guid.NewGuid()), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task PostChildren_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();

        // Act / Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => PostChild(familyId));
        var family = await GetFamily(owner, familyId);
        family.Children.ShouldBeEmpty();
    }

    [Test]
    public async Task PostChildren_ReturnsUnauthorized_WhenTokenIsMissing()
    {
        // Arrange
        var (_, familyId) = await CreateFamily();
        using var request = PostChild(familyId);

        // Act
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PostChildren_ReturnsUnauthorized_WhenDeviceTokenOfSameFamilyIsSent()
    {
        // Arrange
        var (_, familyId) = await CreateFamily();
        var device = await _host.CreateDevice(familyId);

        // Act
        using var response = await _host.Send(PostChild(familyId), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetChild_ReturnsChild_WhenCallerIsMember()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act
        var fetched = await GetChild(owner, familyId, child.Id);

        // Assert
        fetched.ShouldBe(child);
    }

    [TestCase("GET", TestName = "GetChild_ReturnsNotFound_WhenChildIsUnknown")]
    [TestCase("DELETE", TestName = "DeleteChild_ReturnsNotFound_WhenChildIsUnknown")]
    public async Task ChildEndpoint_ReturnsNotFound_WhenChildIsUnknown(string method)
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();

        // Act
        using var response = await _host.Send(ChildRequest(method, familyId, Guid.NewGuid()), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [TestCase("GET", TestName = "GetChild_ReturnsNotFound_WhenParentIsOfOtherFamily")]
    [TestCase("PUT", TestName = "PutChild_ReturnsNotFound_WhenParentIsOfOtherFamily")]
    [TestCase("DELETE", TestName = "DeleteChild_ReturnsNotFound_WhenParentIsOfOtherFamily")]
    public async Task ChildEndpoint_ReturnsNotFound_WhenParentIsOfOtherFamily(string method)
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act / Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => ChildRequest(method, familyId, child.Id));
        var stored = await GetChild(owner, familyId, child.Id);
        stored.ShouldBe(child);
    }

    [TestCase("GET", TestName = "GetChild_ReturnsNotFound_WhenChildBelongsToOtherFamily")]
    [TestCase("PUT", TestName = "PutChild_ReturnsNotFound_WhenChildBelongsToOtherFamily")]
    [TestCase("DELETE", TestName = "DeleteChild_ReturnsNotFound_WhenChildBelongsToOtherFamily")]
    public async Task ChildEndpoint_ReturnsNotFound_WhenChildBelongsToOtherFamily(string method)
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var (otherOwner, otherFamilyId) = await CreateFamily();
        var child = await CreateChild(otherOwner, otherFamilyId);

        // Act
        using var response = await _host.Send(ChildRequest(method, familyId, child.Id), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var stored = await GetChild(otherOwner, otherFamilyId, child.Id);
        stored.ShouldBe(child);
    }

    [TestCase("GET", TestName = "GetChild_ReturnsNotFound_WhenFamilyIdIsOfOtherFamily")]
    [TestCase("PUT", TestName = "PutChild_ReturnsNotFound_WhenFamilyIdIsOfOtherFamily")]
    [TestCase("DELETE", TestName = "DeleteChild_ReturnsNotFound_WhenFamilyIdIsOfOtherFamily")]
    public async Task ChildEndpoint_ReturnsNotFound_WhenFamilyIdIsOfOtherFamily(string method)
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var (_, otherFamilyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act
        using var response = await _host.Send(ChildRequest(method, otherFamilyId, child.Id), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var stored = await GetChild(owner, familyId, child.Id);
        stored.ShouldBe(child);
    }

    [TestCase("GET", TestName = "GetChild_ReturnsNotFound_WhenRouteNamesAnotherVisibleFamily")]
    [TestCase("PUT", TestName = "PutChild_ReturnsNotFound_WhenRouteNamesAnotherVisibleFamily")]
    [TestCase("DELETE", TestName = "DeleteChild_ReturnsNotFound_WhenRouteNamesAnotherVisibleFamily")]
    public async Task ChildEndpoint_ReturnsNotFound_WhenRouteNamesAnotherVisibleFamily(string method)
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var (otherOwner, otherFamilyId) = await CreateFamily();
        var child = await CreateChild(otherOwner, otherFamilyId);
        await FamilyMemberDatabase.Add(_host.Database.ConnectionString, otherFamilyId, owner.ParentId, Cancellation);
        var visible = await GetChild(owner, otherFamilyId, child.Id);
        visible.ShouldBe(child);

        // Act
        using var response = await _host.Send(ChildRequest(method, familyId, child.Id), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var stored = await GetChild(owner, otherFamilyId, child.Id);
        stored.ShouldBe(child);
        _removed.ShouldNotContain(removed => removed.ChildId == child.Id);
    }

    [Test]
    public async Task PutChild_ReturnsUpdatedChild_WhenRequestIsValid()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act
        using var response = await _host.Send(PutChild(familyId, child.Id, "Annie", "owl"), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = await Read<ChildProfileResponse>(response);
        updated.ShouldBe(new ChildProfileResponse(child.Id, "Annie", "owl"));
        var stored = await GetChild(owner, familyId, child.Id);
        stored.ShouldBe(updated);
    }

    [Test]
    public async Task PutChild_ClearsAvatar_WhenAvatarIsNull()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act
        using var response = await _host.Send(PutChild(familyId, child.Id, "Anna", null), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var stored = await GetChild(owner, familyId, child.Id);
        stored.Avatar.ShouldBeNull();
    }

    [Test]
    public async Task PutChild_ReturnsBadRequest_WhenNameIsInvalid()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act
        using var response = await _host.Send(PutChild(familyId, child.Id, string.Empty, "owl"), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var stored = await GetChild(owner, familyId, child.Id);
        stored.ShouldBe(child);
    }

    [Test]
    public async Task DeleteChild_ReturnsNoContent_WhenChildExists()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act
        using var response = await _host.Send(ChildRequest("DELETE", familyId, child.Id), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var deleted = await _host.Send(ChildRequest("GET", familyId, child.Id), owner.Token);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var family = await GetFamily(owner, familyId);
        family.Children.ShouldBeEmpty();
    }

    [Test]
    public async Task DeleteChild_PublishesChildProfileRemoved_WhenChildExists()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act
        using var response = await _host.Send(ChildRequest("DELETE", familyId, child.Id), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _removed.ShouldContain(new ChildProfileRemoved(familyId, child.Id));
    }

    [Test]
    public async Task DeleteChild_PublishesNothing_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);

        // Act / Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => ChildRequest("DELETE", familyId, child.Id));
        _removed.ShouldNotContain(removed => removed.ChildId == child.Id);
    }

    [Test]
    public async Task GetFamily_ReturnsChildrenWithAvatar_WhenFamilyHasChildren()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var first = await CreateChild(owner, familyId, "Zoe", "raven");
        var second = await CreateChild(owner, familyId, "Anna", "owl");

        // Act
        var family = await GetFamily(owner, familyId);

        // Assert
        family.Children.ShouldBe([
            new FamilyChildResponse(first.Id, "Zoe", "raven"),
            new FamilyChildResponse(second.Id, "Anna", "owl"),
        ]);
    }

    [Test]
    public async Task GetFamily_ListsOnlyOwnChildren_WhenTwoFamiliesHaveChildren()
    {
        // Arrange
        var (firstOwner, firstFamilyId) = await CreateFamily();
        var (secondOwner, secondFamilyId) = await CreateFamily();
        var firstChild = await CreateChild(firstOwner, firstFamilyId);
        var secondChild = await CreateChild(secondOwner, secondFamilyId);

        // Act
        var first = await GetFamily(firstOwner, firstFamilyId);
        var second = await GetFamily(secondOwner, secondFamilyId);

        // Assert
        first.Children.ShouldHaveSingleItem().Id.ShouldBe(firstChild.Id);
        second.Children.ShouldHaveSingleItem().Id.ShouldBe(secondChild.Id);
    }

    [Test]
    public async Task PostChildren_LogsNoNameOrAvatar_WhenChildIsAdded()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        _host.ClearLogs();

        // Act
        await CreateChild(owner, familyId, PrivateName, PrivateAvatar);

        // Assert
        AssertLogsDoNotContainChildData();
    }

    [Test]
    public async Task PutChild_LogsNoNameOrAvatar_WhenChildIsUpdated()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId);
        _host.ClearLogs();

        // Act
        using var response = await _host.Send(PutChild(familyId, child.Id, PrivateName, PrivateAvatar), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertLogsDoNotContainChildData();
    }

    [Test]
    public async Task DeleteChild_LogsNoNameOrAvatar_WhenChildIsRemoved()
    {
        // Arrange
        var (owner, familyId) = await CreateFamily();
        var child = await CreateChild(owner, familyId, PrivateName, PrivateAvatar);
        _host.ClearLogs();

        // Act
        using var response = await _host.Send(ChildRequest("DELETE", familyId, child.Id), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AssertLogsDoNotContainChildData();
    }

    private async Task<(TestParent Owner, Guid FamilyId)> CreateFamily()
    {
        var owner = await _host.CreateParent();
        var request = new HttpRequestMessage(HttpMethod.Post, FamiliesPath)
        {
            Content = JsonContent.Create(new CreateFamilyRequest("Smith", "Europe/Berlin")),
        };
        using var response = await _host.Send(request, owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var family = await Read<FamilyResponse>(response);
        return (owner, family.Id);
    }

    private async Task<FamilyResponse> GetFamily(TestParent owner, Guid familyId)
    {
        using var response = await _host.Send(
            new HttpRequestMessage(HttpMethod.Get, $"{FamiliesPath}/{familyId}"),
            owner.Token
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await Read<FamilyResponse>(response);
    }

    private async Task<ChildProfileResponse> CreateChild(
        TestParent owner,
        Guid familyId,
        string name = "Anna",
        string? avatar = "fox"
    )
    {
        using var response = await _host.Send(PostChild(familyId, name, avatar), owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await Read<ChildProfileResponse>(response);
    }

    private async Task<ChildProfileResponse> GetChild(TestParent owner, Guid familyId, Guid childId)
    {
        using var response = await _host.Send(ChildRequest("GET", familyId, childId), owner.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await Read<ChildProfileResponse>(response);
    }

    private static HttpRequestMessage PostChild(Guid familyId, string name = "Anna", string? avatar = "fox") =>
        new(HttpMethod.Post, $"{FamiliesPath}/{familyId}/children")
        {
            Content = JsonContent.Create(new ChildProfileRequest(name, avatar)),
        };

    private static HttpRequestMessage PutChild(Guid familyId, Guid childId, string name, string? avatar) =>
        new(HttpMethod.Put, $"{FamiliesPath}/{familyId}/children/{childId}")
        {
            Content = JsonContent.Create(new ChildProfileRequest(name, avatar)),
        };

    private static HttpRequestMessage ChildRequest(string method, Guid familyId, Guid childId) =>
        method == "PUT"
            ? PutChild(familyId, childId, "Annie", "owl")
            : new HttpRequestMessage(new HttpMethod(method), $"{FamiliesPath}/{familyId}/children/{childId}");

    private static async Task<T> Read<T>(HttpResponseMessage response)
        where T : class
    {
        var body = await response.Content.ReadFromJsonAsync<T>(Cancellation);
        return body.ShouldNotBeNull();
    }

    private void AssertLogsDoNotContainChildData()
    {
        var logs = _host.LogTexts();
        logs.ShouldNotContain(text => text.Contains(PrivateName, StringComparison.Ordinal));
        logs.ShouldNotContain(text => text.Contains(PrivateAvatar, StringComparison.Ordinal));
    }
}
