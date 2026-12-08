namespace GameOver.Notifications.Application.Email;

public sealed record RenderedEmail(string Subject, string TextBody, string HtmlBody)
{
    public override string ToString() => nameof(RenderedEmail);
}
