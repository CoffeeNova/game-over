using GameOver.Host.Bootstrap;

var builder = WebApplication.CreateBuilder(args).UseEnvironmentConfigurationOnly();
builder.Services.AddGameOverHost(builder.Configuration);

var app = builder.Build();
app.MapGameOverEndpoints();
app.Run();
