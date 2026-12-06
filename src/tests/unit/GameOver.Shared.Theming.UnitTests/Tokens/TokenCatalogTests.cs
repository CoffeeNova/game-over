using System.Text.RegularExpressions;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.UnitTests.Tokens;

internal sealed class TokenCatalogTests
{
    [Test]
    public void TokenCatalog_HasUniqueNames_WhenLoaded()
    {
        // Arrange
        var names = TokenCatalog.Tokens.Select(token => token.Name).ToList();

        // Act
        var distinct = names.Distinct(StringComparer.Ordinal).Count();

        // Assert
        distinct.ShouldBe(names.Count);
    }

    [Test]
    public void TokenCatalog_HasUniqueResourceKeys_WhenLoaded()
    {
        // Arrange
        var keys = TokenCatalog
            .Tokens.SelectMany(token =>
                new[] { token.ResourceKey, token.ResourceKey + "Brush", token.ResourceKey + "Thickness" }
            )
            .ToList();

        // Act
        var distinct = keys.Distinct(StringComparer.Ordinal).Count();

        // Assert
        distinct.ShouldBe(keys.Count);
    }

    [Test]
    public void TokenCatalog_NamesMatchScheme_WhenLoaded()
    {
        // Arrange
        var scheme = new Regex(@"^[a-z][a-z0-9]*(-[a-z0-9]+)*(\.[a-z0-9]+(-[a-z0-9]+)*)+$");

        // Act
        var invalid = TokenCatalog.Tokens.Where(token => !scheme.IsMatch(token.Name)).Select(token => token.Name);

        // Assert
        invalid.ShouldBeEmpty();
    }

    [TestCase("color.on-surface", "ColorOnSurface")]
    [TestCase("font.body.line-height", "FontBodyLineHeight")]
    [TestCase("space.2", "Space2")]
    public void ResourceKey_IsPascalCase_WhenNameHasSegments(string name, string expected)
    {
        // Arrange
        var definition = new TokenDefinition(name, TokenType.Dimension);

        // Act
        var key = definition.ResourceKey;

        // Assert
        key.ShouldBe(expected);
    }

    [TestCase("color.on-surface", "--color-on-surface")]
    [TestCase("font.body.line-height", "--font-body-line-height")]
    public void CssName_ReplacesDotsWithHyphens_WhenNameHasSegments(string name, string expected)
    {
        // Arrange
        var definition = new TokenDefinition(name, TokenType.Dimension);

        // Act
        var cssName = definition.CssName;

        // Assert
        cssName.ShouldBe(expected);
    }
}
