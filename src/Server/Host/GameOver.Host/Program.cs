using GameOver.Host;
using GameOver.Host.Bootstrap;
using GameOver.Host.Migrations;
using GameOver.Host.OpenApi;

// Options (--key=value) come from tooling such as WebApplicationFactory and dotnet ef; any other first argument must
// be a known command, so a mistyped command fails instead of starting the API.
if (args is [var command, ..] && !command.StartsWith('-') && command != MigrateCommand.Name)
{
    await Console.Error.WriteLineAsync($"Unknown command '{command}'. Supported command: {MigrateCommand.Name}.");
    return 2;
}

var builder = WebApplication.CreateBuilder(args).UseEnvironmentConfigurationOnly().AddOpenApiGenerationPlaceholders();
builder.Services.AddGameOverHost(builder.Configuration);

var app = builder.Build();

if (args is [MigrateCommand.Name, ..])
{
    await app.Services.MigrateModules(CancellationToken.None);
    return 0;
}

app.MapGameOverEndpoints();
app.MapContractProbe();
await app.RunAsync();
return 0;
