using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class RegistrationTests
{
    private const string Registrations = "/api/v1/registrations";
    private const string Email = "parent@example.com";
    private const string Password = "abcdefgh1";
    private const string FloorSetting = "Identity:Registration:MinimumResponseTime";

    private RegistrationDatabase _database = null!;
    private GameOverFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public async Task SetUp()
    {
        _database = await RegistrationDatabase.Create();
        _factory = new GameOverFactory(_database.ConnectionString);
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Register_Returns202AndStoresUnverifiedAccount_WhenEmailIsNew()
    {
        // Arrange
        const string SpacedPassword = " abcdefgh1 ";

        // Act
        using var response = await Post(" Parent+Kids@Example.COM ", SpacedPassword);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await response.Content.ReadAsByteArrayAsync()).ShouldBeEmpty();
        var row = await _database.SingleUser();
        row.Email.ShouldBe("parent+kids@example.com");
        row.UserName.ShouldBe("parent+kids@example.com");
        row.EmailConfirmed.ShouldBeFalse();
        row.Id.Version.ShouldBe(7);
        (await CheckPassword("parent+kids@example.com", SpacedPassword)).ShouldBeTrue();
    }

    [Test]
    public async Task Register_ReturnsIdenticalResponse_WhenEmailAlreadyExists()
    {
        // Arrange
        using var first = await Post(Email, Password);

        // Act
        using var second = await Post(" PARENT@example.com ", Password);

        // Assert
        second.StatusCode.ShouldBe(first.StatusCode);
        HeadersExceptDate(second).ShouldBe(HeadersExceptDate(first));
        (await second.Content.ReadAsByteArrayAsync()).ShouldBe(await first.Content.ReadAsByteArrayAsync());
        (await _database.CountUsers()).ShouldBe(1);
    }

    [TestCase("abcdef1", "PasswordTooShort")]
    [TestCase("abcdefghijklmn", "PasswordNeedsLetterAndDigit")]
    [TestCase("password123", "PasswordTooCommon")]
    [TestCase(Email, "PasswordEqualsEmail")]
    public async Task Register_Returns400WithCode_WhenPasswordViolatesPolicy(string password, string code)
    {
        // Arrange
        var body = new { email = Email, password };

        // Act
        using var response = await _client.PostAsJsonAsync(Registrations, body);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PasswordErrors(response)).ShouldContain(code);
        (await _database.CountUsers()).ShouldBe(0);
    }

    [TestCase("abcdef1", "PasswordTooShort")]
    [TestCase("abcdefghijklmn", "PasswordNeedsLetterAndDigit")]
    [TestCase("password123", "PasswordTooCommon")]
    [TestCase(Email, "PasswordEqualsEmail")]
    public async Task Register_Returns400WithCode_WhenPasswordViolatesPolicyAndEmailExists(string password, string code)
    {
        // Arrange
        using var registered = await Post(Email, Password);

        // Act
        using var response = await Post(Email, password);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PasswordErrors(response)).ShouldContain(code);
    }

    [TestCase("{", "application/json", HttpStatusCode.BadRequest)]
    [TestCase("", "application/json", HttpStatusCode.BadRequest)]
    [TestCase("email=a@example.com", "text/plain", HttpStatusCode.UnsupportedMediaType)]
    public async Task Register_IsRejected_WhenBodyIsMalformed(string body, string mediaType, HttpStatusCode status)
    {
        // Arrange
        using var content = new StringContent(body, Encoding.UTF8, mediaType);

        // Act
        using var response = await _client.PostAsync(Registrations, content);

        // Assert
        response.StatusCode.ShouldBe(status);
        (await _database.CountUsers()).ShouldBe(0);
    }

    [Test]
    public async Task Register_Returns400_WhenEmailHas255Characters()
    {
        // Arrange
        const string Domain = "@example.com";
        var email = new string('a', 255 - Domain.Length) + Domain;

        // Act
        using var response = await Post(email, Password);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _database.CountUsers()).ShouldBe(0);
    }

    [Test]
    public async Task Register_LeavesOneRow_WhenSameNewEmailRegistersConcurrently()
    {
        // Arrange
        var body = new { email = Email, password = Password };

        // Act
        var responses = await _database.RaceRegistrations(_client, body, 5);

        // Assert
        var statuses = responses.Select(response => response.StatusCode).ToList();
        statuses.ShouldAllBe(status =>
            status == HttpStatusCode.Accepted || status == HttpStatusCode.InternalServerError
        );
        statuses.Count(status => status == HttpStatusCode.Accepted).ShouldBe(1);
        (await _database.CountUsers()).ShouldBe(1);
    }

    [Test]
    public async Task Create_ThrowsWithErrorCodesOnly_WhenAccountAlreadyExists()
    {
        // Arrange
        using var registered = await Post(Email, Password);
        await using var scope = _factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IParentAccounts>();

        // Act
        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            accounts.Create(Email, Password, CancellationToken.None)
        );

        // Assert
        exception.Message.ShouldContain("DuplicateUserName");
        exception.Message.ShouldNotContain("@");
    }

    [Test]
    public async Task Register_TakesAtLeastMinimumResponseTime_WhenAccepted()
    {
        // Arrange
        var floor = TimeSpan.FromSeconds(1);
        await using var factory = CreateFactoryWithFloor("00:00:01");
        using var client = factory.CreateClient();

        // Act
        var created = await Measure(client, Password);
        var duplicate = await Measure(client, Password);
        var rejected = await Measure(client, "short");

        // Assert
        await TestContext.Out.WriteLineAsync($"new={created} duplicate={duplicate} rejected={rejected}");
        created.ShouldBeGreaterThanOrEqualTo(floor);
        duplicate.ShouldBeGreaterThanOrEqualTo(floor);
        rejected.ShouldBeLessThan(floor);
    }

    [TestCase(null)]
    [TestCase("00:00:00")]
    public async Task Register_Returns202WithoutWaiting_WhenMinimumResponseTimeIsZeroOrNotConfigured(string? value)
    {
        // Arrange
        await using var factory = new GameOverFactory(
            _database.ConnectionString,
            services => services.AddSingleton<TimeProvider>(new FrozenTimeProvider()),
            value is null ? null : new Dictionary<string, string?> { [FloorSetting] = value }
        );
        using var client = factory.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        // Act
        var request = new { email = Email, password = Password };
        using var response = await client.PostAsJsonAsync(Registrations, request, timeout.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [TestCase("-00:00:01")]
    [TestCase("00:00:05.001")]
    public async Task Start_Fails_WhenMinimumResponseTimeIsOutOfRange(string value)
    {
        // Arrange
        await using var factory = CreateFactoryWithFloor(value);

        // Act
        Func<HttpClient> start = factory.CreateClient;

        // Assert
        start.ShouldThrow<OptionsValidationException>().Message.ShouldContain(FloorSetting);
    }

    private GameOverFactory CreateFactoryWithFloor(string value) =>
        new(_database.ConnectionString, settings: new Dictionary<string, string?> { [FloorSetting] = value });

    private Task<HttpResponseMessage> Post(string email, string password) =>
        _client.PostAsJsonAsync(Registrations, new { email, password });

    private async Task<bool> CheckPassword(string email, string password)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ParentUser>>();
        var user = await users.FindByEmailAsync(email);
        return user is not null && await users.CheckPasswordAsync(user, password);
    }

    private static async Task<TimeSpan> Measure(HttpClient client, string password)
    {
        var stopwatch = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync(Registrations, new { email = Email, password });
        return stopwatch.Elapsed;
    }

    private static List<string> HeadersExceptDate(HttpResponseMessage response) =>
        [
            .. response
                .Headers.NonValidated.Concat(response.Content.Headers.NonValidated)
                .Where(header => !string.Equals(header.Key, "Date", StringComparison.OrdinalIgnoreCase))
                .Select(header => $"{header.Key}: {header.Value}")
                .Order(StringComparer.Ordinal),
        ];

    private static async Task<IReadOnlyList<string?>> PasswordErrors(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = problem.RootElement.GetProperty("errors").GetProperty("password");
        return [.. errors.EnumerateArray().Select(error => error.GetString())];
    }

    // No time passes and no timer fires, so a request that waits for any floor never completes.
    private sealed class FrozenTimeProvider : TimeProvider
    {
        public override long GetTimestamp() => 0;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }
}
