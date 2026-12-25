using System.Security.Cryptography;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

// IDeviceIdentities through the host's container, the module's unit of work, and PostgreSQL; the provider is a fake.
public sealed class DeviceIdentitiesTests
{
    private const string RowSql = """
        SELECT family_id, public_key, issuer, subject, key_id, status, deactivated_at IS NOT NULL
        FROM identity.device_identities WHERE device_id = @id
        """;

    private const string ColumnsSql = """
        SELECT string_agg(column_name, ',' ORDER BY column_name) FROM information_schema.columns
        WHERE table_schema = 'identity' AND table_name = 'device_identities'
        """;

    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly Guid _familyId = Guid.NewGuid();
    private string _publicKey = null!;
    private MigratedDatabase _database = null!;
    private FakeMachineIdentityProvider _provider = null!;
    private GameOverFactory _factory = null!;

    [SetUp]
    public async Task SetUp()
    {
        using var rsa = RSA.Create(2048);
        _publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        _database = await MigratedDatabase.Create();
        _provider = new FakeMachineIdentityProvider();
        _factory = new GameOverFactory(_database.ConnectionString, services =>
            services.Replace(ServiceDescriptor.Singleton<IMachineIdentities>(_provider))
        );
    }

    [TearDown]
    public async Task TearDown() => await _factory.DisposeAsync();

    [Test]
    public async Task Create_StoresIdentityAndReturnsSignInData_WhenRequestIsValid()
    {
        // Act
        var result = await Create();

        // Assert
        var model = result.Value.ShouldBeOfType<DeviceIdentityModel>();
        var user = _provider.Users[_deviceId];
        user.FamilyId.ShouldBe(_familyId);
        user.PublicKey.ShouldBe(_publicKey);
        model.Subject.ShouldBe(user.Subject);
        model.KeyId.ShouldBe(user.KeyId);
        model.TokenEndpoint.ShouldBe(FakeMachineIdentityProvider.SignIn.TokenEndpoint);
        model.Scopes.ShouldBe(FakeMachineIdentityProvider.SignIn.Scopes);
        var row = await Row();
        row.ShouldBe([_familyId, _publicKey, TestIssuer.Authority, user.Subject, user.KeyId!, "Active", false]);
    }

    [Test]
    public async Task Create_StoresOnlyIdentityColumns_WhenRequestIsValid()
    {
        // Act
        await Create();

        // Assert
        var columns = await Scalar(ColumnsSql);
        columns.ShouldBe("created_at,deactivated_at,device_id,family_id,issuer,key_id,public_key,status,subject");
    }

    [Test]
    public async Task Create_CreatesOneMachineUser_WhenTwoCallsRace()
    {
        // Act
        var results = await Task.WhenAll(Create(), Create());

        // Assert
        results.ShouldAllBe(result => result.Value is DeviceIdentityModel);
        _provider.CreateCalls.ShouldBe(1);
        var keyIds = results.Select(result => ((DeviceIdentityModel)result.Value!).KeyId).Distinct();
        keyIds.ShouldHaveSingleItem().ShouldBe(_provider.Users[_deviceId].KeyId);
    }

    [Test]
    public async Task Create_CompletesIdentity_WhenRetriedAfterProviderFailure()
    {
        // Arrange
        _provider.FailNextReplaceKey = true;
        var failed = await Create();
        failed.Value.ShouldBeOfType<IdentityProviderUnavailableError>();
        var rowAfterFailure = await Row();

        // Act
        var result = await Create();

        // Assert
        rowAfterFailure.ShouldBeNull();
        result.Value.ShouldBeOfType<DeviceIdentityModel>();
        _provider.CreateCalls.ShouldBe(1);
        var row = await Row();
        row.ShouldNotBeNull();
    }

    [Test]
    public async Task Create_ReturnsValidationErrorAndStoresNothing_WhenKeyIsTooSmall()
    {
        // Arrange
        using var rsa = RSA.Create(1024);
        _publicKey = rsa.ExportSubjectPublicKeyInfoPem();

        // Act
        var result = await Create();

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        var row = await Row();
        row.ShouldBeNull();
        _provider.CreateCalls.ShouldBe(0);
    }

    [Test]
    public async Task Deactivate_DeactivatesIdentityAndHidesIt_WhenIdentityIsActive()
    {
        // Arrange
        await Create();

        // Act
        var result = await Call(identities => identities.Deactivate(_deviceId, Cancellation));

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityDeactivated>();
        _provider.Users[_deviceId].IsActive.ShouldBeFalse();
        var row = await Row();
        row.ShouldNotBeNull();
        row[5].ShouldBe("Deactivated");
        row[6].ShouldBe(true);
        var found = await Call(identities => identities.Find(_deviceId, Cancellation));
        found.Value.ShouldBeOfType<NotFoundError>();
    }

    [Test]
    public async Task Find_ReturnsIdentity_WhenIdentityIsActive()
    {
        // Arrange
        await Create();

        // Act
        var result = await Call(identities => identities.Find(_deviceId, Cancellation));

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityModel>().DeviceId.ShouldBe(_deviceId);
    }

    [Test]
    public async Task Find_ReturnsNotFound_WhenDeviceIsUnknown()
    {
        // Act
        var result = await Call(identities => identities.Find(Guid.NewGuid(), Cancellation));

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private Task<CreateDeviceIdentityResult> Create() =>
        Call(identities =>
            identities.Create(
                new CreateDeviceIdentityRequest(_deviceId, _familyId, _publicKey, DateTimeOffset.MaxValue),
                Cancellation
            )
        );

    private async Task<T> Call<T>(Func<IDeviceIdentities, Task<T>> call)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await call(scope.ServiceProvider.GetRequiredService<IDeviceIdentities>());
    }

    private async Task<object[]?> Row()
    {
        await using var connection = await Open();
        await using var command = new NpgsqlCommand(RowSql, connection);
        command.Parameters.AddWithValue("id", _deviceId);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        if (!await reader.ReadAsync(Cancellation))
            return null;
        var values = new object[reader.FieldCount];
        reader.GetValues(values);
        return values;
    }

    private async Task<object?> Scalar(string sql)
    {
        await using var connection = await Open();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Cancellation);
    }

    private async Task<NpgsqlConnection> Open()
    {
        var builder = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(Cancellation);
        return connection;
    }
}
