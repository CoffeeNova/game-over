using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using OpenIddictSpike.WebClient;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");

var apiBase = new Uri(builder.Configuration["ApiBaseAddress"] ?? "http://localhost:5200/");

// Authorization code with PKCE through the framework's OIDC support (no client secret in the browser).
builder.Services.AddOidcAuthentication(options => builder.Configuration.Bind("Oidc", options.ProviderOptions));

builder
    .Services.AddHttpClient("api", client => client.BaseAddress = apiBase)
    .AddHttpMessageHandler(services =>
        services.GetRequiredService<AuthorizationMessageHandler>().ConfigureHandler([apiBase.ToString()])
    );

await builder.Build().RunAsync();
