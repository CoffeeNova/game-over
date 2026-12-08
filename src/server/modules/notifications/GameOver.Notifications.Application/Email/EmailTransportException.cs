namespace GameOver.Notifications.Application.Email;

// The message is fixed on purpose: SMTP replies often repeat the recipient address, so no server text is kept.
public sealed class EmailTransportException : Exception
{
    private const string FixedMessage = "The email transport failed.";

    public EmailTransportException(int? statusCode)
        : base(FixedMessage)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
