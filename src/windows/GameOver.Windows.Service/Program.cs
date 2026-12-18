using GameOver.Windows.Service.Bootstrap;
using GameOver.Windows.Service.Hosting;

using var host = ServiceHostFactory.CreateBuilder(args, ServiceHostPaths.ForMachine()).Build();
await host.RunAsync();
