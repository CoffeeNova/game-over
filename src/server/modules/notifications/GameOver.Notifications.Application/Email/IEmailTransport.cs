namespace GameOver.Notifications.Application.Email;

public interface IEmailTransport
{
    Task Send(string address, RenderedEmail content, CancellationToken cancellationToken);
}
