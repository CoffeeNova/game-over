using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application.Verification.Specifications;
using GameOver.Identity.Domain.Verification;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Application.Verification;

internal sealed class EmailLimits : IEmailLimits
{
    public const int PerAccount = 3;
    public static readonly TimeSpan PerAccountWindow = TimeSpan.FromMinutes(10);

    private readonly IReadRepository<SentEmail> _sentEmails;
    private readonly EmailVerificationOptions _options;
    private readonly ILogger<EmailLimits> _logger;

    public EmailLimits(
        IReadRepository<SentEmail> sentEmails,
        IOptions<EmailVerificationOptions> options,
        ILogger<EmailLimits> logger
    )
    {
        _sentEmails = sentEmails;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<bool> Allows(Guid? userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (userId is { } id && await IsAccountLimitReached(id, now, cancellationToken))
            return false;

        if (!await IsBelowCap(TimeSpan.FromHours(1), _options.GlobalHourlyCap, now, cancellationToken))
            return false;

        return await IsBelowCap(TimeSpan.FromDays(1), _options.GlobalDailyCap, now, cancellationToken);
    }

    private async Task<bool> IsAccountLimitReached(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sent = await _sentEmails.Count(new SentEmailsSince(now - PerAccountWindow, userId), cancellationToken);
        return sent >= PerAccount;
    }

    private async Task<bool> IsBelowCap(
        TimeSpan window,
        int cap,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var sent = await _sentEmails.Count(new SentEmailsSince(now - window), cancellationToken);
        if (sent < cap)
            return true;

        _logger.LogWarning("Global email cap reached.");
        return false;
    }
}
