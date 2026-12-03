using GameOver.Windows.Application.Bootstrap;
using GameOver.Windows.Infrastructure.Bootstrap;

// Temporary: proves the CI workflow fails on a compiler warning (CS0219). Reverted before merge.
var unused = 1;
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsApplication().AddWindowsInfrastructure();

builder.Build().Run();
