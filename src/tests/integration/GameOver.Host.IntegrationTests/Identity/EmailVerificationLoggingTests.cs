using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Notifications.Application.Email;
using GameOver.Notifications.Contracts.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using static GameOver.Host.IntegrationTests.Identity.VerifyEmailRequests;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class EmailVerificationLoggingTests
{
    private const string HostingCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";
    private const string OwnerEmail = "log-probe-owner@example.com";
    private const string OtherEmail = "log-probe-other@example.com";
    private const string Password = "Pr0be-secret-value";

    // Part of every form of the probe addresses, including JSON-escaped and URL-encoded ones.
    private const string EmailFragment = "log-probe";
    private static readonly TimeSpan _sendTimeout = TimeSpan.FromSeconds(60);

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    // The email goes through the real queue and worker; only the transport is replaced by one that fails with the
    // recipient address in the exception message (MailKit against a closed port takes seconds per attempt on Windows).
    [TestCase("Testing")]
    [TestCase("Production")]
    public async Task EmailVerification_LogsNoEmailTokenOrLink(string environmentName)
    {
        // Arrange
        var database = await RegistrationDatabase.Create();
        var time = new FakeTimeProvider(EmailVerificationTestHost.Start);
        var emails = new EmailVerificationTestHost.CapturingEmailNotifications();
        await using var factory = CreateFactory(database, environmentName, time, emails);
        using var client = factory.CreateClient();
        List<string> tokens = [];

        // Act
        await Register(client, OwnerEmail);
        tokens.Add(Token(emails));
        await Register(client, OwnerEmail);
        tokens.Add(Token(emails));
        await OpenAndConfirmPage(client, tokens[^1]);
        await OpenAndConfirmPage(client, tokens[0]);
        await OpenAndConfirmPage(client, "unknown-token-value");
        await Register(client, OwnerEmail);
        await Register(client, OwnerEmail);
        await Register(client, OtherEmail);
        tokens.Add(Token(emails));
        time.Advance(TimeSpan.FromDays(8));
        await RunCleanup(factory);
        await OpenAndConfirmPage(client, tokens[^1]);
        await WaitForSendFailures(factory, time, emails.Verifications.Count + emails.Notices.Count);

        // Assert
        emails.Verifications.Count.ShouldBe(3);
        emails.Notices.Count.ShouldBe(1, "the verified account gets one notice and the over-limit request sends none");
        (await database.CountUsers()).ShouldBe(1, "cleanup deleted the old unverified account");
        var records = factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();
        ShouldCoverTheInterestingRecords(records);
        var texts = records.SelectMany(LogCapture.Texts).ToList();
        texts.ShouldNotContain(text => text.Contains(EmailFragment, StringComparison.OrdinalIgnoreCase));
        texts.ShouldNotContain(text => text.Contains(Password, StringComparison.Ordinal));
        texts.ShouldNotContain(text => text.Contains("verify-email?token", StringComparison.OrdinalIgnoreCase));
        foreach (var token in tokens)
        {
            texts.ShouldNotContain(text => text.Contains(token, StringComparison.Ordinal));
            texts.ShouldNotContain(text => text.Contains(Uri.EscapeDataString(token), StringComparison.Ordinal));
            texts.ShouldNotContain(text => text.Contains(WebUtility.UrlEncode(token), StringComparison.Ordinal));
        }

        records.ShouldNotContain(record =>
            LogCapture.IsFrom(record, HostingCategory) && record.Level < LogLevel.Warning
        );
    }

    // Proves the assertion above can see a leak: with the Hosting category raised again, the request-start line
    // carries the token in the query string.
    [Test]
    public async Task RequestStartLine_CarriesTheQueryString_WhenHostingFilterIsRaised()
    {
        // Arrange
        var database = await RegistrationDatabase.Create();
        await using var factory = new GameOverFactory(database.ConnectionString, services =>
            services.AddLogging(logging =>
                logging
                    .SetMinimumLevel(LogLevel.Trace)
                    .AddFilter(HostingCategory, LogLevel.Information)
                    .AddFakeLogging()
            )
        );
        using var client = factory.CreateClient();

        // Act
        (await Get(client, "probe-token-value")).Dispose();

        // Assert
        var records = factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();
        records
            .SelectMany(LogCapture.Texts)
            .ShouldContain(text => text.Contains("verify-email?token=probe-token-value", StringComparison.Ordinal));
    }

    [Test]
    public async Task HostingRequestLines_AreNotLogged_WhenTestRaisesTheMinimumLevelToTrace()
    {
        // Arrange
        var database = await RegistrationDatabase.Create();
        await using var factory = new GameOverFactory(database.ConnectionString, services =>
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging())
        );
        using var client = factory.CreateClient();

        // Act
        (await Get(client, "probe-token-value")).Dispose();

        // Assert
        var records = factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();
        records.ShouldNotContain(record =>
            LogCapture.IsFrom(record, HostingCategory) && record.Level < LogLevel.Warning
        );
        records.SelectMany(LogCapture.Texts).ShouldNotContain(text => text.Contains("probe-token-value"));
    }

    // Provider-specific rules outrank provider-less ones, so configuration such as Logging__Console__LogLevel__Default
    // would re-enable the Hosting request-start line (it carries the token) unless the host re-applies Warning per
    // provider. The probe provider answers to the "Console" alias, which is what the configuration keys address.
    [TestCaseSource(nameof(ProviderSpecificSettings))]
    public async Task HostingRequestLines_AreNotLogged_WhenProviderSpecificConfigurationRaisesLevels(
        Dictionary<string, string?> settings
    )
    {
        // Arrange
        var database = await RegistrationDatabase.Create();
        var probe = new ConsoleAliasProbeProvider();
        await using var factory = new GameOverFactory(
            database.ConnectionString,
            services => services.AddLogging(logging => logging.AddProvider(probe)),
            settings
        );
        using var client = factory.CreateClient();

        // Act
        (await Get(client, "probe-token-value")).Dispose();

        // Assert
        var entries = probe.Entries;
        entries.ShouldContain(entry => entry.Category.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        entries.ShouldNotContain(entry => entry.Category == HostingCategory && entry.Level < LogLevel.Warning);
        entries.ShouldNotContain(entry => entry.Message.Contains("probe-token-value", StringComparison.Ordinal));
    }

    private static IEnumerable<TestCaseData> ProviderSpecificSettings()
    {
        yield return new TestCaseData(
            new Dictionary<string, string?> { ["Logging:Console:LogLevel:Default"] = "Information" }
        ).SetName("Console default Information");
        yield return new TestCaseData(
            new Dictionary<string, string?>
            {
                ["Logging:Console:LogLevel:Default"] = "Trace",
                ["Logging:Console:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics"] = "Information",
            }
        ).SetName("Console Hosting.Diagnostics Information");
    }

    private static GameOverFactory CreateFactory(
        RegistrationDatabase database,
        string environmentName,
        FakeTimeProvider time,
        EmailVerificationTestHost.CapturingEmailNotifications emails
    ) =>
        new(
            database.ConnectionString,
            services =>
            {
                // Like production, only the level that lets everything through is raised: a provider-specific rule
                // here would re-enable the Hosting lines.
                services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
                services.AddSingleton<TimeProvider>(time);
                CaptureAndForward(services, emails);
                services.RemoveAll<IEmailTransport>();
                services.AddSingleton<IEmailTransport, AddressLeakingTransport>();
            },
            environmentName: environmentName
        );

    // The real queue stays in place; the decorator only remembers what was handed over.
    private static void CaptureAndForward(
        IServiceCollection services,
        EmailVerificationTestHost.CapturingEmailNotifications emails
    )
    {
        var original = services.Last(descriptor => descriptor.ServiceType == typeof(IEmailNotifications));
        services.Remove(original);
        services.AddSingleton<IEmailNotifications>(serviceProvider => new ForwardingNotifications(
            emails,
            (IEmailNotifications)original.ImplementationFactory!(serviceProvider)
        ));
    }

    private static async Task Register(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync(
            EmailVerificationTestHost.Registrations,
            new { email, password = Password }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    private static string Token(EmailVerificationTestHost.CapturingEmailNotifications emails) =>
        TokenOf(emails.Verifications[^1].Link);

    private static async Task OpenAndConfirmPage(HttpClient client, string token)
    {
        (await Get(client, token)).Dispose();
        (await Post(client, token)).Dispose();
    }

    private static async Task RunCleanup(GameOverFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var jobs = scope.ServiceProvider.GetServices<ICleanupJob>().ToList();
        jobs.ShouldNotBeEmpty();
        foreach (var job in jobs)
            await job.Run(Cancellation);
    }

    // The worker waits between retries on the fake clock, so the clock is moved forward until every email has failed.
    private static async Task WaitForSendFailures(GameOverFactory factory, FakeTimeProvider time, int expected)
    {
        var collector = factory.Services.GetRequiredService<FakeLogCollector>();
        var clock = Stopwatch.StartNew();
        while (collector.GetSnapshot().Count(IsSendFailure) < expected)
        {
            if (clock.Elapsed > _sendTimeout)
                throw new TimeoutException($"Fewer than {expected} send failures were logged.");

            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(20), Cancellation);
        }
    }

    private static bool IsSendFailure(FakeLogRecord record) =>
        LogCapture.IsFrom(record, "GameOver.Notifications") && record.Level == LogLevel.Error;

    // Without these the test could pass only because nothing relevant was captured.
    private static void ShouldCoverTheInterestingRecords(IReadOnlyList<FakeLogRecord> records)
    {
        records.ShouldContain(record =>
            record.Level <= LogLevel.Debug && LogCapture.IsFrom(record, "Microsoft.AspNetCore")
        );
        records.ShouldContain(record =>
            record.Level <= LogLevel.Debug && LogCapture.IsFrom(record, "Microsoft.EntityFramework")
        );
        records.ShouldContain(record => LogCapture.IsFrom(record, "GameOver.Notifications"));
    }

    private sealed class ForwardingNotifications : IEmailNotifications
    {
        private readonly IEmailNotifications _capture;
        private readonly IEmailNotifications _real;

        public ForwardingNotifications(IEmailNotifications capture, IEmailNotifications real)
        {
            _capture = capture;
            _real = real;
        }

        public void QueueVerificationEmail(VerificationEmail email)
        {
            _capture.QueueVerificationEmail(email);
            _real.QueueVerificationEmail(email);
        }

        public void QueueAccountExistsNotice(AccountExistsNotice notice)
        {
            _capture.QueueAccountExistsNotice(notice);
            _real.QueueAccountExistsNotice(notice);
        }
    }

    [ProviderAlias("Console")]
    private sealed class ConsoleAliasProbeProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<Entry> _entries = new();

        public IReadOnlyList<Entry> Entries => [.. _entries];

        public ILogger CreateLogger(string categoryName) => new ProbeLogger(categoryName, _entries);

        public void Dispose() { }

        public sealed record Entry(string Category, LogLevel Level, string Message);

        private sealed class ProbeLogger : ILogger
        {
            private readonly string _category;
            private readonly ConcurrentQueue<Entry> _entries;

            public ProbeLogger(string category, ConcurrentQueue<Entry> entries)
            {
                _category = category;
                _entries = entries;
            }

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            ) => _entries.Enqueue(new Entry(_category, logLevel, formatter(state, exception)));
        }
    }

    // A server reply that repeats the recipient, as SMTP servers do.
    private sealed class AddressLeakingTransport : IEmailTransport
    {
        public Task Send(string address, RenderedEmail content, CancellationToken cancellationToken) =>
            throw new InvalidOperationException($"550 5.1.1 <{address}> recipient rejected: {content.Subject}");
    }
}
