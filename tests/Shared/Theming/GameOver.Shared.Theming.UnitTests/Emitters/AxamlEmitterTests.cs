using System.Xml.Linq;
using GameOver.Shared.Theming.Emitters;
using GameOver.Shared.Theming.Themes;
using GameOver.Shared.Theming.Tokens;
using GameOver.Shared.Theming.UnitTests.Snapshots;
using GameOver.Shared.Theming.UnitTests.Themes;

namespace GameOver.Shared.Theming.UnitTests.Emitters;

internal sealed class AxamlEmitterTests
{
    [Test]
    public void Emit_MatchesSnapshot_WhenThemeIsLight()
    {
        // Arrange
        var theme = RepositoryThemes.Load("light");

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        Snapshot.Match(axaml, "tests/Shared/Theming/GameOver.Shared.Theming.UnitTests/Snapshots/light.axaml");
    }

    [Test]
    public void Emit_WritesAlphaFirst_WhenColorHasAlpha()
    {
        // Arrange
        var theme = Single("color.scrim", TokenType.Color, new ColorValue(0x1B, 0x1D, 0x22, 0xB3));

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        axaml.ShouldContain("""<Color x:Key="ColorScrim">#B31B1D22</Color>""");
        axaml.ShouldContain("""<SolidColorBrush x:Key="ColorScrimBrush" Color="#B31B1D22" />""");
    }

    [Test]
    public void Emit_WritesOpaqueAlpha_WhenColorIsOpaque()
    {
        // Arrange
        var theme = Single("color.surface", TokenType.Color, new ColorValue(0xFF, 0xFF, 0xFF, 0xFF));

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        axaml.ShouldContain("""<Color x:Key="ColorSurface">#FFFFFFFF</Color>""");
    }

    [Test]
    public void Emit_WritesDoubleAndThickness_WhenTokenIsDimension()
    {
        // Arrange
        var theme = Single("space.2", TokenType.Dimension, new DimensionValue(8));

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        axaml.ShouldContain("""<x:Double x:Key="Space2">8</x:Double>""");
        axaml.ShouldContain("""<Thickness x:Key="Space2Thickness">8</Thickness>""");
    }

    [Test]
    public void Emit_WritesCornerRadius_WhenTokenIsRadius()
    {
        // Arrange
        var theme = Single("radius.md", TokenType.Radius, new DimensionValue(8));

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        axaml.ShouldContain("""<CornerRadius x:Key="RadiusMd">8</CornerRadius>""");
        axaml.ShouldNotContain("Thickness");
    }

    [TestCase(100, "Thin")]
    [TestCase(400, "Normal")]
    [TestCase(600, "SemiBold")]
    [TestCase(900, "Black")]
    public void Emit_WritesWeightName_WhenTokenIsFontWeight(int weight, string expected)
    {
        // Arrange
        var theme = Single("font.body.weight", TokenType.FontWeight, new FontWeightValue(weight));

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        axaml.ShouldContain($"""<FontWeight x:Key="FontBodyWeight">{expected}</FontWeight>""");
    }

    [Test]
    [SetCulture("ru-RU")]
    public void Emit_UsesInvariantNumbers_WhenCurrentCultureIsRussian()
    {
        // Arrange
        var theme = Single(
            "elevation.1",
            TokenType.Shadow,
            new ShadowValue(0.5, 1, 2.25, 0, new ColorValue(0, 0, 0, 0x33))
        );

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        axaml.ShouldContain("""<BoxShadows x:Key="Elevation1">0.5 1 2.25 0 #33000000</BoxShadows>""");
    }

    [Test]
    public void Emit_OmitsGenericFamily_WhenFontFamilyHasOne()
    {
        // Arrange
        var theme = Single(
            "font.family.base",
            TokenType.FontFamily,
            new FontFamilyValue(["Segoe UI", "Arial"], "sans-serif")
        );

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        axaml.ShouldContain("""<FontFamily x:Key="FontFamilyBase">Segoe UI, Arial</FontFamily>""");
    }

    [Test]
    public void Emit_IsWellFormedXml_WhenThemeIsLight()
    {
        // Arrange
        var theme = RepositoryThemes.Load("light");

        // Act
        var axaml = AxamlEmitter.Emit(theme);

        // Assert
        Should.NotThrow(() => XDocument.Parse(axaml));
        axaml.ShouldNotContain('\r');
        axaml.ShouldEndWith("</ResourceDictionary>\n");
    }

    private static Theme Single(string name, TokenType type, TokenValue value) =>
        new("probe", [new ThemeToken(new TokenDefinition(name, type), value)]);
}
