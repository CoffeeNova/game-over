namespace GameOver.Notifications.Application.Email;

internal sealed record QueuedEmail(Guid MessageId, EmailKind Kind, string To, RenderedEmail Content)
{
    public override string ToString() => nameof(QueuedEmail);
}
