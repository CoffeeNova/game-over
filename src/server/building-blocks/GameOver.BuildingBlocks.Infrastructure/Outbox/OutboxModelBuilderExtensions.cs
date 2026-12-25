using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

public static class OutboxModelBuilderExtensions
{
    extension(ModelBuilder modelBuilder)
    {
        /// <summary>
        /// Maps the table that stores the module's integration events until they are delivered, in the module's schema.
        /// A module that declares an integration event calls it in <c>OnModelCreating</c>.
        /// </summary>
        public ModelBuilder AddOutbox()
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            return modelBuilder.Entity<OutboxMessage>(message =>
            {
                message.ToTable("outbox_messages");
                message.HasKey(e => e.Id);
                message.Property(e => e.Id).ValueGeneratedNever();
                message.Property(e => e.Payload).HasColumnType("jsonb");
            });
        }
    }
}
