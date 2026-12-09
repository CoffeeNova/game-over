using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GameOver.Notifications.Application.Email;

internal sealed class EmailSenderWorker : BackgroundService
{
    private static readonly TimeSpan[] _retryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)];

    private readonly EmailQueue _queue;
    private readonly IEmailTransport _transport;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EmailSenderWorker> _logger;

    public EmailSenderWorker(
        EmailQueue queue,
        IEmailTransport transport,
        TimeProvider timeProvider,
        ILogger<EmailSenderWorker> logger
    )
    {
        _queue = queue;
        _transport = transport;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // Stopping first closes the queue and waits until it is empty; only when the host's shutdown token fires does the
    // base class cancel the send that is still running.
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Complete();
        try
        {
            if (ExecuteTask is not null)
                await ExecuteTask.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogUndelivered();
        }

        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var email in _queue.Reader.ReadAllAsync(stoppingToken))
                await Send(email, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Not logged: the stopping token fires only after StopAsync gave up waiting, and StopAsync has already
            // logged what was left. Rethrowing would end the worker as canceled instead of completed.
        }
    }

    // A failed send must never end the worker, and no exception may escape: the host would log its message, which can
    // repeat the recipient address. Only cancellation is rethrown; the message ID, template kind, and SMTP status code
    // are the only things logged.
    private async Task Send(QueuedEmail email, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await _transport.Send(email.To, email.Content, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                if (attempt == _retryDelays.Length || IsPermanent(exception))
                {
                    LogFailure(email, exception);
                    return;
                }
            }

            await Task.Delay(_retryDelays[attempt], _timeProvider, cancellationToken);
        }
    }

    // SMTP replies 5xx for permanent failures (RFC 5321, section 4.2.1); sending the same message again gets the same
    // reply. 4xx replies and connection failures are transient and retried.
    private static bool IsPermanent(Exception exception) => exception is EmailTransportException { StatusCode: >= 500 };

    private void LogUndelivered() =>
        _logger.LogWarning(
            "Email sender stopped before the queue was empty; {QueuedCount} queued emails were not sent.",
            _queue.Reader.Count
        );

    private void LogFailure(QueuedEmail email, Exception exception)
    {
        var kind = email.Kind;
        var messageId = email.MessageId;
        // A string, not int?: with int? the logging generator did not intercept this call, and the fallback failed at
        // run time in tests (a generator assembly missing from the output).
        var code = (exception as EmailTransportException)?.StatusCode?.ToString(CultureInfo.InvariantCulture);
        var statusCode = code ?? "unknown";
        _logger.LogError(
            "Sending a {EmailKind} email with ID {MessageId} failed with SMTP status {StatusCode}.",
            kind,
            messageId,
            statusCode
        );
    }
}
