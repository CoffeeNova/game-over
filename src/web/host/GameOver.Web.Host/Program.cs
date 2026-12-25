using GameOver.Web.Host.Bootstrap;

var builder = WebApplication.CreateBuilder(args).UseConfigurationSources().UseLoggingFilters();
builder.Services.AddPanelHost(builder.Configuration);

var app = builder.Build();

app.UsePanelHost();
app.MapPanelHostEndpoints();
await app.RunAsync();
