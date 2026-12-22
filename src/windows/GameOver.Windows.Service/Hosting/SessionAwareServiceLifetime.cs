using System.ServiceProcess;
using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Service.Hosting;

internal sealed class SessionAwareServiceLifetime : WindowsServiceLifetime
{
    private readonly ISessionTracker _tracker;

    public SessionAwareServiceLifetime(
        IHostEnvironment environment,
        IHostApplicationLifetime applicationLifetime,
        ILoggerFactory loggerFactory,
        IOptions<HostOptions> hostOptions,
        IOptions<WindowsServiceLifetimeOptions> serviceOptions,
        ISessionTracker tracker
    )
        : base(environment, applicationLifetime, loggerFactory, hostOptions, serviceOptions)
    {
        _tracker = tracker;
        CanHandleSessionChangeEvent = true;
    }

    // The notification is only a signal: they can arrive out of order, so the reason and session are not used.
    protected override void OnSessionChange(SessionChangeDescription changeDescription)
    {
        base.OnSessionChange(changeDescription);
        _tracker.Refresh();
    }
}
