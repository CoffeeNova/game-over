using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Application.Pairing.PreviewPairing;
using GameOver.Devices.Domain.Pairing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Devices.UnitTests.Pairing;

public sealed class PreviewPairingHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _familyId = Guid.NewGuid();
    private readonly Guid _parentId = Guid.NewGuid();
    private IReadRepository<PairingRequest> _pairings = null!;
    private ICallerContext _caller = null!;
    private PreviewPairingHandler _handler = null!;

    private const string Code = "BCDFGHJK";

    [SetUp]
    public void SetUp()
    {
        _pairings = Substitute.For<IReadRepository<PairingRequest>>();
        _caller = Substitute.For<ICallerContext>();
        _caller.Caller.Returns(new ParentCaller(_parentId));
        _caller.FamilyIds.Returns([_familyId]);
        _handler = new PreviewPairingHandler(_caller, _pairings, new FakeTimeProvider(_now));
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenCallerIsNotFamilyMember()
    {
        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(Guid.NewGuid(), Code), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _pairings.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsPreview_WhenPending()
    {
        // Arrange
        Found(Started());

        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(_familyId, Code), Cancellation);

        // Assert
        var preview = result.Value.ShouldBeOfType<PairingPreviewModel>();
        preview.ShouldBe(new PairingPreviewModel("Windows 11", "1.2.3", _now));
    }

    [Test]
    public async Task Handle_ReturnsPreview_WhenResumable()
    {
        // Arrange
        var pairing = Started();
        pairing.Claim(Guid.NewGuid(), _familyId, "PC", _parentId, _now);
        Found(pairing);

        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(_familyId, Code), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingPreviewModel>();
    }

    [TestCase("")]
    [TestCase("BCD")]
    [TestCase("AAAAAAAA")]
    public async Task Handle_ReturnsCodeError_WhenCodeIsMalformed(string code)
    {
        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(_familyId, code), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        _pairings.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenCodeIsUnknown()
    {
        // Arrange
        _pairings
            .FirstOrDefault(Arg.Any<ISpecification<PairingRequest>>(), Cancellation)
            .Returns((PairingRequest?)null);

        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(_familyId, Code), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenAccessIsUnavailable()
    {
        // Arrange
        var pairing = Started();
        pairing.Claim(Guid.NewGuid(), _familyId, "PC", Guid.NewGuid(), _now);
        Found(pairing);

        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(_familyId, Code), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenCompletedByCaller()
    {
        // Arrange
        var pairing = Started();
        pairing.Claim(Guid.NewGuid(), _familyId, "PC", _parentId, _now);
        pairing.Complete(_now);
        Found(pairing);

        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(_familyId, Code), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenLapsedByCaller()
    {
        // Arrange
        var pairing = Started();
        pairing.Claim(Guid.NewGuid(), _familyId, "PC", _parentId, _now.AddMinutes(-10));
        Found(pairing);

        // Act
        var result = await _handler.Handle(new PreviewPairingQuery(_familyId, Code), Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private void Found(PairingRequest pairing) =>
        _pairings.FirstOrDefault(Arg.Any<ISpecification<PairingRequest>>(), Cancellation).Returns(pairing);

    private static PairingRequest Started() =>
        PairingRequest
            .Start(UserCode.From(Code), "normalized key", "Windows 11", "1.2.3", _now)
            .Value.ShouldBeOfType<PairingRequest>();
}
