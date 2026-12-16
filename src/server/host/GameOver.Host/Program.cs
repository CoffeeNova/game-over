using GameOver.Families.Api.Bootstrap;
using GameOver.Host.Bootstrap;
using GameOver.Host.Jobs;
using GameOver.Host.Migrations;
using GameOver.Host.OpenApi;
using GameOver.Identity.Api.Bootstrap;

// Options (--key=value) come from tooling such as WebApplicationFactory and dotnet ef; any other first argument must
// be a known command, so a mistyped command fails instead of starting the API.
if (
    args is [var command, ..]
    && !command.StartsWith('-')
    && command is not (MigrateCommand.Name or CleanupCommand.Name)
)
{
    await Console.Error.WriteLineAsync(
        $"Unknown command '{command}'. Supported commands: {MigrateCommand.Name}, {CleanupCommand.Name}."
    );
    return 2;
}

var builder = WebApplication
    .CreateBuilder(args)
    .UseConfigurationSources()
    .UseLoggingFilters()
    .AddOpenApiGenerationPlaceholders();
builder.Services.AddGameOverHost(builder.Configuration);

var app = builder.Build();

if (args is [MigrateCommand.Name, ..])
{
    await app.Services.MigrateModules(CancellationToken.None);
    return 0;
}

if (args is [CleanupCommand.Name, ..])
{
    await app.Services.RunCleanupJobs(CancellationToken.None);
    return 0;
}

app.UseTrustedProxies();
app.UseExceptionHandler();
app.UseIdentityPages();
app.UseAuthentication();
app.UseAuthorization();
app.UseFamilyScope();
app.UseRateLimiter();
app.MapStaticAssets();
app.MapGameOverEndpoints();
await app.RunAsync();
return 0;
