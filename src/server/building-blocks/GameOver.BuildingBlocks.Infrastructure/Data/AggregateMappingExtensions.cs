using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

public static class AggregateMappingExtensions
{
    extension<T>(EntityTypeBuilder<T> builder)
        where T : AggregateRoot
    {
        public void MapAggregate(string tableName)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.ToTable(tableName);
            builder.HasKey(aggregate => aggregate.Id);
            builder.Property(aggregate => aggregate.Id).ValueGeneratedNever();
            builder.Ignore(aggregate => aggregate.DomainEvents);
        }
    }
}
