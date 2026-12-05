using GameOver.Shared.Theming.Themes;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.UnitTests.Themes;

internal sealed class ThemeLoaderTests
{
    [Test]
    public void Load_ReturnsTheme_WhenThemeIsComplete()
    {
        // Arrange
        var json = new ThemeJsonBuilder().WithTopLevel("$schema", "\"theme.schema.json\"").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        var theme = result.Value.ShouldBeOfType<Theme>();
        theme.Id.ShouldBe("light");
        theme.Tokens.Count.ShouldBe(TokenCatalog.Tokens.Count);
    }

    [Test]
    public void Load_ReturnsTokensInCatalogOrder_WhenFileOrderDiffers()
    {
        // Arrange
        var json = new ThemeJsonBuilder().Reversed().Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        var theme = result.Value.ShouldBeOfType<Theme>();
        theme.Tokens.Select(token => token.Definition).ShouldBe(TokenCatalog.Tokens);
    }

    [Test]
    public void Load_ReturnsMissingToken_WhenTokenIsAbsent()
    {
        // Arrange
        var json = new ThemeJsonBuilder().Without("color.accent").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME003", "color.accent");
    }

    [Test]
    public void Load_ReturnsUnknownToken_WhenTokenIsNotInCatalog()
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("color.acent", "\"#112233\"").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME004", "color.acent");
    }

    [Test]
    public void Load_ReturnsWrongType_WhenColorIsNumber()
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("color.surface", "12").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME005", "color.surface");
    }

    [TestCase("color.surface", "\"#12345\"")]
    [TestCase("color.surface", "\"#GGHHII\"")]
    [TestCase("color.surface", "\"12px\"")]
    [TestCase("font.body.weight", "450")]
    [TestCase("font.body.weight", "1000")]
    [TestCase("font.body.weight", "400.5")]
    [TestCase("color.surface", "\"#1B1D22B3\\n\"")]
    [TestCase("color.surface", "\"#FFFFFF\\n\"")]
    [TestCase("space.2", "-1")]
    [TestCase("space.2", "1e999")]
    [TestCase("radius.md", "-0.5")]
    [TestCase("elevation.1", """{ "x": 1e999, "y": 1, "blur": 3, "spread": 0, "color": "#000000" }""")]
    [TestCase("elevation.1", """{ "x": 0, "y": 1, "blur": 3, "spread": 0, "color": "#000000\n" }""")]
    public void Load_ReturnsInvalidValue_WhenValueIsOutOfFormat(string token, string rawJson)
    {
        // Arrange
        var json = new ThemeJsonBuilder().With(token, rawJson).Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME006", token);
    }

    [Test]
    public void Load_ReturnsInvalidJson_WhenJsonIsMalformed()
    {
        // Arrange
        const string Json = """{ "tokens": { "color.surface": "#FFFFFF", } """;

        // Act
        var result = ThemeLoader.Load("light", Json);

        // Assert
        ShouldHaveIssue(result, "THEME001", null);
    }

    [Test]
    public void Load_ReturnsInvalidJson_WhenJsonHasComments()
    {
        // Arrange
        var json = "// comment\n" + new ThemeJsonBuilder().Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME001", null);
    }

    [Test]
    public void Load_ReturnsUnknownProperty_WhenTopLevelHasExtraProperty()
    {
        // Arrange
        var json = new ThemeJsonBuilder().WithTopLevel("extra", "1").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME002", null);
    }

    [Test]
    public void Load_ReportsMissingTokensObject_WhenTopLevelHasOnlyUnknownProperty()
    {
        // Act
        var result = ThemeLoader.Load("light", """{ "extra": 1 }""");

        // Assert
        var error = result.Value.ShouldBeOfType<ThemeValidationError>();
        error.Issues.Count(issue => issue.Code == "THEME002").ShouldBe(2, string.Join("\n", error.Issues));
    }

    [Test]
    public void Load_ReportsOneStructureIssue_WhenTokensHasWrongType()
    {
        // Act
        var result = ThemeLoader.Load("light", """{ "tokens": [] }""");

        // Assert
        var error = result.Value.ShouldBeOfType<ThemeValidationError>();
        error.Issues.Count(issue => issue.Code == "THEME002").ShouldBe(1, string.Join("\n", error.Issues));
    }

    [TestCase("""{ "$schema": "theme.schema.json" }""")]
    [TestCase("""{ "tokens": [] }""")]
    [TestCase("[]")]
    public void Load_ReturnsInvalidStructure_WhenTokensObjectIsMissing(string json)
    {
        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME002", null);
    }

    [Test]
    public void Load_ReturnsDuplicateKey_WhenTokenAppearsTwice()
    {
        // Arrange
        var json = new ThemeJsonBuilder().WithDuplicate("color.surface", "\"#FFFFFF\"").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME007", "color.surface");
    }

    [Test]
    public void Load_ReturnsDuplicateKey_WhenTopLevelPropertyAppearsTwice()
    {
        // Arrange
        var json = new ThemeJsonBuilder()
            .WithTopLevel("$schema", "\"a.json\"")
            .WithTopLevel("$schema", "\"b.json\"")
            .Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME007", null);
    }

    [TestCase("Light")]
    [TestCase("my theme")]
    [TestCase("1dark")]
    [TestCase("")]
    [TestCase("light\n")]
    public void Load_ReturnsInvalidThemeId_WhenIdBreaksScheme(string themeId)
    {
        // Arrange
        var json = new ThemeJsonBuilder().Build();

        // Act
        var result = ThemeLoader.Load(themeId, json);

        // Assert
        ShouldHaveIssue(result, "THEME008", null);
    }

    [Test]
    public void Load_ReportsAllIssues_WhenSeveralTokensAreInvalid()
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("color.surface", "\"red\"").With("space.2", "\"8px\"").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        var error = result.Value.ShouldBeOfType<ThemeValidationError>();
        error.Issues.Select(issue => issue.Token).ShouldBe(["color.surface", "space.2"], ignoreOrder: true);
    }

    [TestCase("[]")]
    [TestCase("[\"\"]")]
    [TestCase("[\"sans-serif\"]")]
    [TestCase("[\"sans-serif\", \"Arial\"]")]
    [TestCase("[\"Arial\", 3]")]
    [TestCase("[\"Ari\\\"al\"]")]
    [TestCase("[\"Arial, Verdana\"]")]
    [TestCase("[\"Arial;\"]")]
    [TestCase("[\"Arial{\"]")]
    [TestCase("[\"Arial}\"]")]
    [TestCase("[\"<Arial>\"]")]
    [TestCase("[\"Arial & Co\"]")]
    [TestCase("[\"Segoe UI\\n\"]")]
    public void Load_ReturnsInvalidValue_WhenFontFamilyIsUnsafe(string rawJson)
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("font.family.base", rawJson).Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME006", "font.family.base");
    }

    [Test]
    public void Load_SplitsGenericFamily_WhenLastEntryIsGenericKeyword()
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("font.family.base", "[\"Segoe UI\", \"sans-serif\"]").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        var value = TokenValueOf(result, "font.family.base").ShouldBeOfType<FontFamilyValue>();
        value.Names.ShouldBe(["Segoe UI"]);
        value.GenericFamily.ShouldBe("sans-serif");
    }

    [TestCase("""{ "x": 0, "y": 1, "blur": 3, "color": "#000000" }""")]
    [TestCase("""{ "x": 0, "y": 1, "blur": 3, "spread": 0, "color": "#000000", "inset": true }""")]
    [TestCase("""{ "x": 0, "y": 1, "blur": -3, "spread": 0, "color": "#000000" }""")]
    [TestCase("""{ "x": 0, "y": 1, "blur": 3, "spread": 0, "color": "black" }""")]
    [TestCase("""{ "x": "0", "y": 1, "blur": 3, "spread": 0, "color": "#000000" }""")]
    public void Load_ReturnsInvalidValue_WhenShadowIsMalformed(string rawJson)
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("elevation.1", rawJson).Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME006", "elevation.1");
    }

    [Test]
    public void Load_ReturnsDuplicateKey_WhenShadowPropertyAppearsTwice()
    {
        // Arrange
        var json = new ThemeJsonBuilder()
            .With("elevation.1", """{ "x": 0, "x": 0, "y": 1, "blur": 3, "spread": 0, "color": "#000000" }""")
            .Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        ShouldHaveIssue(result, "THEME007", "elevation.1");
    }

    [Test]
    public void Load_AcceptsNegativeOffsets_WhenShadowHasThem()
    {
        // Arrange
        var json = new ThemeJsonBuilder()
            .With("elevation.1", """{ "x": -1, "y": -2, "blur": 3, "spread": -4, "color": "#000000" }""")
            .Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        var value = TokenValueOf(result, "elevation.1").ShouldBeOfType<ShadowValue>();
        value.ShouldBe(new ShadowValue(-1, -2, 3, -4, new ColorValue(0, 0, 0, 255)));
    }

    [TestCase("\"#ffffff\"", 255, 255, 255, 255)]
    [TestCase("\"#1B1D22B3\"", 0x1B, 0x1D, 0x22, 0xB3)]
    public void Load_ParsesColor_WhenHexIsValid(string rawJson, int r, int g, int b, int a)
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("color.surface", rawJson).Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        TokenValueOf(result, "color.surface").ShouldBe(new ColorValue((byte)r, (byte)g, (byte)b, (byte)a));
    }

    [Test]
    public void Load_ParsesFractionalDimension_WhenValueHasDecimals()
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("space.2", "8.5").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        TokenValueOf(result, "space.2").ShouldBe(new DimensionValue(8.5));
    }

    [Test]
    public void Load_ParsesRadius_WhenTokenIsRadius()
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("radius.md", "8").Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        TokenValueOf(result, "radius.md").ShouldBe(new RadiusValue(8));
    }

    [TestCase("400.0")]
    [TestCase("4e2")]
    public void Load_ParsesFontWeight_WhenNumberIsIntegral(string rawJson)
    {
        // Arrange
        var json = new ThemeJsonBuilder().With("font.body.weight", rawJson).Build();

        // Act
        var result = ThemeLoader.Load("light", json);

        // Assert
        TokenValueOf(result, "font.body.weight").ShouldBe(new FontWeightValue(400));
    }

    [TestCaseSource(nameof(ThemeFiles))]
    public void AllThemes_AreValid_WhenLoadedFromRepository(string path)
    {
        // Arrange
        var json = File.ReadAllText(path);

        // Act
        var result = ThemeLoader.Load(Path.GetFileNameWithoutExtension(path), json);

        // Assert
        result.Value.ShouldBeOfType<Theme>(
            result.Value is ThemeValidationError error ? string.Join("\n", error.Issues) : null
        );
    }

    private static IEnumerable<string> ThemeFiles() =>
        Directory
            .GetFiles(RepositoryPaths.ThemesDirectory, "*.json")
            .Where(path => Path.GetFileName(path) != "theme.schema.json")
            .Order(StringComparer.Ordinal);

    private static void ShouldHaveIssue(ThemeLoadResult result, string code, string? token)
    {
        var error = result.Value.ShouldBeOfType<ThemeValidationError>();
        error.Issues.ShouldContain(
            issue => issue.Code == code && issue.Token == token,
            string.Join("\n", error.Issues)
        );
    }

    private static TokenValue TokenValueOf(ThemeLoadResult result, string token)
    {
        var theme = result.Value.ShouldBeOfType<Theme>(
            result.Value is ThemeValidationError error ? string.Join("\n", error.Issues) : null
        );
        return theme.Tokens.Single(item => item.Definition.Name == token).Value;
    }
}
