namespace GameOver.Notifications.Application.Email;

// Throws EmailTransportException when the server refuses the message or the connection fails.
public interface IEmailTransport
{
    Task Send(string address, RenderedEmail content, CancellationToken cancellationToken);
}
