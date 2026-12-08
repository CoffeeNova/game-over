using GameOver.BuildingBlocks.Domain;

namespace GameOver.Identity.Domain.Verification;

public sealed class PendingRegistration : AggregateRoot
{
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(24);

    private PendingRegistration() { }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public string Locale { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public static PendingRegistration Start(
        Guid userId,
        string passwordHash,
        string locale,
        string tokenHash,
        DateTimeOffset now
    ) =>
        new()
        {
            UserId = userId,
            PasswordHash = passwordHash,
            Locale = locale,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = now + LinkLifetime,
        };

    public bool IsValidAt(DateTimeOffset now) => now < ExpiresAt;
}
