using GameOver.Windows.Application.Bootstrap;
using GameOver.Windows.Infrastructure.Bootstrap;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsApplication().AddWindowsInfrastructure();

builder.Build().Run();
