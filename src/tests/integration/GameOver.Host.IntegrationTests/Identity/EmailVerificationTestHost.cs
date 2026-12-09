using System.Collections.Concurrent;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Infrastructure.Accounts;
using GameOver.Notifications.Contracts.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Host.IntegrationTests.Identity;

// The host with a real database, a controllable clock, and a capturing fake in place of the email queue, so a test
// sees what the Identity module handed to Notifications and no send ever retries against the unused SMTP port.
internal sealed class EmailVerificationTestHost : IAsyncDisposable
{
    public const string Registrations = "/api/v1/registrations";

    public static readonly DateTimeOffset Start = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private EmailVerificationTestHost(
        GameOverFactory factory,
        FakeTimeProvider time,
        CapturingEmailNotifications emails
    )
    {
        Factory = factory;
        Time = time;
        Emails = emails;
        Client = factory.CreateClient();
    }

    public GameOverFactory Factory { get; }

    public FakeTimeProvider Time { get; }

    public CapturingEmailNotifications Emails { get; }

    public HttpClient Client { get; }

    // sendThroughQueue keeps the real queue and worker behind the capture, for tests that need the send path.
    public static EmailVerificationTestHost Create(
        RegistrationDatabase database,
        IReadOnlyDictionary<string, string?>? settings = null,
        string environmentName = "Testing",
        Action<IServiceCollection>? configureServices = null,
        bool sendThroughQueue = false
    )
    {
        var time = new FakeTimeProvider(Start);
        var emails = new CapturingEmailNotifications();
        var factory = new GameOverFactory(
            database.ConnectionString,
            services =>
            {
                if (sendThroughQueue)
                    CaptureAndForwardEmails(services, emails);
                else
                    CaptureEmails(services, emails);

                services.AddSingleton<TimeProvider>(time);
                configureServices?.Invoke(services);
            },
            settings,
            environmentName
        );
        return new EmailVerificationTestHost(factory, time, emails);
    }

    // For tests that build their own factory and still must not send through the real queue.
    public static void CaptureEmails(IServiceCollection services, CapturingEmailNotifications emails)
    {
        services.RemoveAll<IEmailNotifications>();
        services.AddSingleton<IEmailNotifications>(emails);
    }

    public async Task<HttpResponseMessage> Register(
        string email,
        string password,
        string? locale = null,
        string? acceptLanguage = null
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Registrations);
        request.Content = JsonContent.Create(
            new
            {
                email,
                password,
                locale,
            }
        );
        if (acceptLanguage is not null)
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);

        return await Client.SendAsync(request);
    }

    public async Task<Guid> UserId(string normalizedEmail)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IParentAccounts>();
        var account = await accounts.Find(normalizedEmail, CancellationToken.None);
        return account!.Id;
    }

    public string HashPassword(string password)
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IParentAccounts>().HashPassword(password);
    }

    public bool PasswordMatches(string passwordHash, string password)
    {
        using var scope = Factory.Services.CreateScope();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<ParentUser>>();
        return hasher.VerifyHashedPassword(new ParentUser(), passwordHash, password)
            != PasswordVerificationResult.Failed;
    }

    public async Task Activate(Guid userId, string passwordHash, string locale)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IParentAccounts>();
        await accounts.Activate(userId, passwordHash, locale, CancellationToken.None);
        var unitOfWork = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(IdentityModule.Key);
        await unitOfWork.SaveChanges(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
    }

    // For log tests: every hand-over to Notifications fails.
    public static void FailEmails(IServiceCollection services)
    {
        services.RemoveAll<IEmailNotifications>();
        services.AddSingleton<IEmailNotifications, FailingEmailNotifications>();
    }

    private static void CaptureAndForwardEmails(IServiceCollection services, CapturingEmailNotifications emails)
    {
        var original = services.Last(descriptor => descriptor.ServiceType == typeof(IEmailNotifications));
        services.Remove(original);
        services.AddSingleton<IEmailNotifications>(serviceProvider => new ForwardingEmailNotifications(
            emails,
            (IEmailNotifications)original.ImplementationFactory!(serviceProvider)
        ));
    }

    private sealed class ForwardingEmailNotifications : IEmailNotifications
    {
        private readonly IEmailNotifications _capture;
        private readonly IEmailNotifications _real;

        public ForwardingEmailNotifications(IEmailNotifications capture, IEmailNotifications real)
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

    private sealed class FailingEmailNotifications : IEmailNotifications
    {
        public void QueueVerificationEmail(VerificationEmail email) =>
            throw new InvalidOperationException("Queue is broken.");

        public void QueueAccountExistsNotice(AccountExistsNotice notice) =>
            throw new InvalidOperationException("Queue is broken.");
    }

    internal sealed class CapturingEmailNotifications : IEmailNotifications
    {
        private readonly ConcurrentQueue<VerificationEmail> _verifications = new();
        private readonly ConcurrentQueue<AccountExistsNotice> _notices = new();

        public IReadOnlyList<VerificationEmail> Verifications => [.. _verifications];

        public IReadOnlyList<AccountExistsNotice> Notices => [.. _notices];

        public void QueueVerificationEmail(VerificationEmail email) => _verifications.Enqueue(email);

        public void QueueAccountExistsNotice(AccountExistsNotice notice) => _notices.Enqueue(notice);
    }
}
