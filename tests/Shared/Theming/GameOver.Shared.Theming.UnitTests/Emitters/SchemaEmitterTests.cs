using System.Text.Json;
using GameOver.Shared.Theming.Emitters;
using GameOver.Shared.Theming.Tokens;
using GameOver.Shared.Theming.UnitTests.Snapshots;

namespace GameOver.Shared.Theming.UnitTests.Emitters;

internal sealed class SchemaEmitterTests
{
    [Test]
    public void Emit_MatchesCommittedSchema_WhenCatalogUnchanged()
    {
        // Act
        var schema = SchemaEmitter.Emit();

        // Assert
        Snapshot.Match(schema, "src/Shared/Theming/themes/theme.schema.json");
    }

    [Test]
    public void Emit_RequiresEveryCatalogToken_WhenCalled()
    {
        // Act
        using var schema = JsonDocument.Parse(SchemaEmitter.Emit());

        // Assert
        var tokens = schema.RootElement.GetProperty("properties").GetProperty("tokens");
        tokens
            .GetProperty("required")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ShouldBe(TokenCatalog.Tokens.Select(token => token.Name));
        tokens.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
        schema.RootElement.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
    }

    [Test]
    public void Emit_ReferencesTypeDefinition_WhenTokenIsListed()
    {
        // Act
        using var schema = JsonDocument.Parse(SchemaEmitter.Emit());

        // Assert
        var properties = schema.RootElement.GetProperty("properties").GetProperty("tokens").GetProperty("properties");
        properties.GetProperty("color.surface").GetProperty("$ref").GetString().ShouldBe("#/$defs/color");
        properties.GetProperty("radius.md").GetProperty("$ref").GetString().ShouldBe("#/$defs/dimension");
        properties.GetProperty("font.body.weight").GetProperty("$ref").GetString().ShouldBe("#/$defs/fontWeight");
        properties.GetProperty("elevation.1").GetProperty("$ref").GetString().ShouldBe("#/$defs/shadow");
    }

    [Test]
    public void Emit_UsesLfAndTwoSpaces_WhenCalled()
    {
        // Act
        var schema = SchemaEmitter.Emit();

        // Assert
        schema.ShouldNotContain('\r');
        schema.ShouldContain("\n  \"$schema\":");
        schema.ShouldEndWith("}\n");
    }
}
