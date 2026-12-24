using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.IntegrationTests;

public sealed class ConfigurationTests
{
    private const string ClientSecret = "Oidc:ClientSecret";

    [Test]
    public async Task Start_Throws_WhenSettingIsMissing()
    {
        // Arrange
        await using var factory = new PanelHostFactory(omit: ClientSecret);

        // Act and Assert
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        exception.Message.ShouldContain(ClientSecret);
    }

    [Test]
    public async Task Start_IgnoresFiles_WhenSettingsFileExists()
    {
        // Arrange
        var folder = Directory.CreateTempSubdirectory("gameover-web-host-");
        try
        {
            const string Settings = """{ "Oidc": { "ClientSecret": "from-file" } }""";
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "appsettings.json"), Settings);
            await using var factory = new PanelHostFactory(omit: ClientSecret);
            await using var hostInFolder = factory.WithWebHostBuilder(builder =>
                builder.UseContentRoot(folder.FullName)
            );

            // Act and Assert
            var exception = Should.Throw<OptionsValidationException>(() => hostInFolder.CreateClient());

            // Assert
            exception.Message.ShouldContain(ClientSecret);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
