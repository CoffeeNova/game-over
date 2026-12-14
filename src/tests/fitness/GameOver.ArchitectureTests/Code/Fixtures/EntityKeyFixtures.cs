using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.EntityKeyFixtures.Domain
{
    public sealed class IdWithoutEntity
    {
        public Guid Id { get; init; }
    }

    public sealed class IdHolder
    {
        public sealed class IdNested
        {
            public int Id { get; init; }
        }
    }

    public sealed class IdDerivingEntity : Entity;

    public sealed class NoIdProperty
    {
        public required Guid OtherId { get; init; }
    }
}

namespace GameOver.EntityKeyFixtures.Application
{
    public sealed class IdOutsideDomain
    {
        public Guid Id { get; init; }
    }
}

namespace GameOver.EntityKeyFixtures.Mapping
{
    // Lookalikes of the relational and Npgsql extensions: the rule matches by method name, and the test project does not reference those packages.
    public static class ProviderLookalikes
    {
        extension(PropertyBuilder<int> builder)
        {
            public void UseIdentityColumn() => ArgumentNullException.ThrowIfNull(builder);

            public void UseIdentityAlwaysColumn() => ArgumentNullException.ThrowIfNull(builder);

            public void UseIdentityByDefaultColumn() => ArgumentNullException.ThrowIfNull(builder);

            public void UseSerialColumn() => ArgumentNullException.ThrowIfNull(builder);

            public void UseHiLo() => ArgumentNullException.ThrowIfNull(builder);

            public void UseSequence() => ArgumentNullException.ThrowIfNull(builder);
        }

        extension(PropertyBuilder<Guid> builder)
        {
            public void HasDefaultValueSql(string sql) => ArgumentNullException.ThrowIfNull(builder);
        }
    }

    public sealed class ValueGeneratedOnAddCaller
    {
        public static void Configure(PropertyBuilder<Guid> builder) => builder.ValueGeneratedOnAdd();
    }

    public sealed class UseIdentityColumnCaller
    {
        public static void Configure(PropertyBuilder<int> builder) => builder.UseIdentityColumn();
    }

    public sealed class UseIdentityAlwaysColumnCaller
    {
        public static void Configure(PropertyBuilder<int> builder) => builder.UseIdentityAlwaysColumn();
    }

    public sealed class UseIdentityByDefaultColumnCaller
    {
        public static void Configure(PropertyBuilder<int> builder) => builder.UseIdentityByDefaultColumn();
    }

    public sealed class UseSerialColumnCaller
    {
        public static void Configure(PropertyBuilder<int> builder) => builder.UseSerialColumn();
    }

    public sealed class UseHiLoCaller
    {
        public static void Configure(PropertyBuilder<int> builder) => builder.UseHiLo();
    }

    public sealed class UseSequenceCaller
    {
        public static void Configure(PropertyBuilder<int> builder) => builder.UseSequence();
    }

    public sealed class HasDefaultValueSqlCaller
    {
        public static void Configure(PropertyBuilder<Guid> builder) => builder.HasDefaultValueSql("gen_random_uuid()");
    }

    // The call sits in a compiler-generated closure type nested in this one.
    public sealed class LambdaCaller
    {
        public static Action<PropertyBuilder<Guid>> Build() => builder => builder.ValueGeneratedOnAdd();
    }

    // The generic overload is named with type arguments (HasDefaultValueSql has none, ValueGeneratedOnAdd is generic in the strongly typed builder).
    public sealed class GenericOverloadCaller
    {
        public static void Configure(PropertyBuilder builder) => builder.ValueGeneratedOnAdd();
    }

    public sealed class ValueGeneratedNeverCaller
    {
        public static void Configure(PropertyBuilder<Guid> builder) => builder.ValueGeneratedNever();
    }
}
