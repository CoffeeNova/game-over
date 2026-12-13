using GameOver.Families.Api.Callers;
using GameOver.Families.Application.Callers;
using Microsoft.AspNetCore.Http;

namespace GameOver.Families.UnitTests.Callers;

[TestFixture]
public sealed class FamilyScopeMiddlewareTests
{
    private ICallerResolver _resolver = null!;
    private bool _nextCalled;
    private FamilyScopeMiddleware _middleware = null!;

    [SetUp]
    public void SetUp()
    {
        _resolver = Substitute.For<ICallerResolver>();
        _nextCalled = false;
        _middleware = new FamilyScopeMiddleware(_ =>
        {
            _nextCalled = true;
            return Task.CompletedTask;
        });
    }

    [Test]
    public async Task InvokeAsync_DoesNotResolveAndCallsNext_WhenNoEndpointMatched()
    {
        // Arrange
        var context = new DefaultHttpContext();

        // Act
        await _middleware.InvokeAsync(context, _resolver);

        // Assert
        await _resolver.DidNotReceiveWithAnyArgs().Resolve(default!, default);
        _nextCalled.ShouldBeTrue();
    }

    [Test]
    public async Task InvokeAsync_ResolvesOnceAndCallsNext_WhenEndpointMatched()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(null, EndpointMetadataCollection.Empty, "test"));

        // Act
        await _middleware.InvokeAsync(context, _resolver);

        // Assert
        await _resolver.Received(1).Resolve(new CallerClaims(null, null, null), context.RequestAborted);
        _nextCalled.ShouldBeTrue();
    }
}
