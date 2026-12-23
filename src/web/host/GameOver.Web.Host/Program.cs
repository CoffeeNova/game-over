using GameOver.Web.Host.PanelFiles;

var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapPanelFiles();
await app.RunAsync();
