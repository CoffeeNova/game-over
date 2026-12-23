using System.Net;
using System.Text.Json;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;

namespace GameOver.Server.E2ETests.Checks;

public sealed class ApiReplyTests
{
    [Test]
    public void Read_Throws_WhenFieldIsMissing()
    {
        // Arrange
        var reply = Reply("""{"parentId":"0193e0a0-0000-7000-8000-000000000001","login":"Pat"}""");

        // Act
        var error = Should.Throw<JsonException>(() => reply.Read<ParentResponse>());

        // Assert
        error.Message.ShouldContain("emailVerified");
    }

    [Test]
    public void Read_ReturnsPendingStatus_WhenIdentityIsLeftOut()
    {
        // Arrange
        var reply = Reply("""{"status":"pending","expiresAt":"2026-01-01T00:10:00Z","interval":5}""");

        // Act
        var status = reply.Read<PairingStatusResponse>();

        // Assert
        status.Status.ShouldBe("pending");
        status.ExpiresAt.ShouldBe(new DateTimeOffset(2026, 1, 1, 0, 10, 0, TimeSpan.Zero));
        status.Interval.ShouldBe(5);
        status.Identity.ShouldBeNull();
    }

    [Test]
    public void FieldNames_ReturnsPropertyNames_WhenBodyIsObject()
    {
        // Arrange
        var reply = Reply("""{"id":"1","displayName":"Masha"}""");

        // Act
        var names = reply.FieldNames;

        // Assert
        names.ShouldBe(["id", "displayName"]);
    }

    [Test]
    public void Require_ReportsStatusWithoutBody_WhenStatusDiffers()
    {
        // Arrange
        var reply = new ApiReply(HttpStatusCode.BadRequest, null, false, """{"code":"secret-code"}""");

        // Act
        var error = Should.Throw<InvalidOperationException>(() => reply.Require(HttpStatusCode.Created, "Confirm"));

        // Assert
        error.Message.ShouldContain("400");
        error.Message.ShouldNotContain("secret-code");
        reply.ToString().ShouldNotContain("secret-code");
    }

    private static ApiReply Reply(string content) => new(HttpStatusCode.OK, null, false, content);
}
