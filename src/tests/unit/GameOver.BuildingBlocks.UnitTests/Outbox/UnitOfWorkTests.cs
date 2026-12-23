using GameOver.BuildingBlocks.Application.Data;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.UnitTests.Outbox;

public sealed class UnitOfWorkTests
{
    [Test]
    public async Task SaveChanges_KeepsDomainEvents_WhenOneMappingThrows()
    {
        // Arrange
        await using var provider = UnreachableOutbox.Services();
        await using var scope = provider.CreateAsyncScope();
        var note = new UnreachableOutbox.Note();
        note.Add();
        note.Remove();
        scope.ServiceProvider.GetRequiredService<UnreachableOutbox.NoteDbContext>().Add(note);
        var unitOfWork = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(UnreachableOutbox.ModuleKey);

        // Act
        var save = unitOfWork.SaveChanges(TestContext.CurrentContext.CancellationToken);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        note.DomainEvents.Count.ShouldBe(2);
    }
}
