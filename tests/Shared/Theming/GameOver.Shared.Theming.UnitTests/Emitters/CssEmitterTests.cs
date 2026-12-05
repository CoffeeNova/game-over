using GameOver.Shared.Theming.Emitters;
using GameOver.Shared.Theming.Themes;
using GameOver.Shared.Theming.Tokens;
using GameOver.Shared.Theming.UnitTests.Snapshots;
using GameOver.Shared.Theming.UnitTests.Themes;

namespace GameOver.Shared.Theming.UnitTests.Emitters;

internal sealed class CssEmitterTests
{
    [Test]
    public void Emit_MatchesSnapshot_WhenThemeIsLight()
    {
        // Arrange
        var theme = RepositoryThemes.Load("light");

        // Act
        var css = CssEmitter.Emit(theme);

        // Assert
        Snapshot.Match(css, "tests/Shared/Theming/GameOver.Shared.Theming.UnitTests/Snapshots/light.css");
    }

    [Test]
    [SetCulture("ru-RU")]
    public void Emit_UsesInvariantNumbers_WhenCurrentCultureIsRussian()
    {
        // Arrange
        var theme = new Theme(
            "probe",
            [
                new ThemeToken(new TokenDefinition("space.2", TokenType.Dimension), new DimensionValue(8.5)),
                new ThemeToken(
                    new TokenDefinition("elevation.1", TokenType.Shadow),
                    new ShadowValue(0.5, 1, 2.25, 0, new ColorValue(0, 0, 0, 255))
                ),
            ]
        );

        // Act
        var css = CssEmitter.Emit(theme);

        // Assert
        css.ShouldContain("    --space-2: 8.5px;\n");
        css.ShouldContain("    --elevation-1: 0.5px 1px 2.25px 0px #000000;\n");
    }

    [Test]
    public void Emit_WritesAlphaLast_WhenColorHasAlpha()
    {
        // Arrange
        var theme = SingleColor(new ColorValue(0x1B, 0x1D, 0x22, 0xB3));

        // Act
        var css = CssEmitter.Emit(theme);

        // Assert
        css.ShouldContain("--color-scrim: #1B1D22B3;");
    }

    [Test]
    public void Emit_OmitsAlpha_WhenColorIsOpaque()
    {
        // Arrange
        var theme = SingleColor(new ColorValue(0xFF, 0xFF, 0xFF, 0xFF));

        // Act
        var css = CssEmitter.Emit(theme);

        // Assert
        css.ShouldContain("--color-scrim: #FFFFFF;");
    }

    [Test]
    public void Emit_UsesLfOnly_WhenCalled()
    {
        // Arrange
        var theme = RepositoryThemes.Load("light");

        // Act
        var css = CssEmitter.Emit(theme);

        // Assert
        css.ShouldNotContain('\r');
        css.ShouldEndWith("}\n");
    }

    private static Theme SingleColor(ColorValue color) =>
        new("probe", [new ThemeToken(new TokenDefinition("color.scrim", TokenType.Color), color)]);
}
