namespace GameOver.Server.E2ETests.Mail;

internal sealed record MailMessage(string Id, string Text)
{
    // The text holds emailed codes.
    public override string ToString() => nameof(MailMessage);
}
