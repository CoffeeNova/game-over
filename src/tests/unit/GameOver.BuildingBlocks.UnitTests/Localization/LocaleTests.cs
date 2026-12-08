using GameOver.BuildingBlocks.Contracts.Localization;

namespace GameOver.BuildingBlocks.UnitTests.Localization;

public sealed class LocaleTests
{
    [Test]
    public void All_ListsTheSevenLocales_InOrder()
    {
        // Assert
        Locale
            .All.Select(locale => locale.Tag)
            .ShouldBe(["en-US", "ru-RU", "es-ES", "pt-BR", "zh-Hans", "it-IT", "fr-FR"]);
        Locale.Default.Tag.ShouldBe("en-US");
    }

    [TestCase("ru-ru", "ru-RU")]
    [TestCase("ZH-hans", "zh-Hans")]
    public void Match_ReturnsLocale_WhenTagIsSupportedInAnyCase(string tag, string expected)
    {
        // Act
        var result = Locale.Match(tag);

        // Assert
        result.ShouldNotBeNull().Tag.ShouldBe(expected);
    }

    [TestCase("en", "en-US")]
    [TestCase("pt", "pt-BR")]
    [TestCase("es", "es-ES")]
    [TestCase("ru", "ru-RU")]
    [TestCase("it", "it-IT")]
    [TestCase("fr", "fr-FR")]
    [TestCase("zh", "zh-Hans")]
    [TestCase("zh-CN", "zh-Hans")]
    [TestCase("zh-SG", "zh-Hans")]
    [TestCase("pt-PT", "pt-BR")]
    [TestCase("en-GB", "en-US")]
    [TestCase("es-MX", "es-ES")]
    [TestCase("fr-CA", "fr-FR")]
    [TestCase("en-AU", "en-US")]
    [TestCase("FR-ca", "fr-FR")]
    [TestCase("pt-AO", "pt-BR")]
    [TestCase("ru-Cyrl-RU", "ru-RU")]
    [TestCase("en-aaaaaaaa-aaaaaaaa-aaaaaaaa-aaaaa", "en-US")]
    public void Match_MapsPartialTag(string tag, string expected)
    {
        // Act
        var result = Locale.Match(tag);

        // Assert
        result.ShouldNotBeNull().Tag.ShouldBe(expected);
    }

    [TestCase("zh-TW")]
    [TestCase("zh-HK")]
    [TestCase("zh-Hant")]
    [TestCase("de-DE")]
    [TestCase("de-CH")]
    [TestCase("zh-Hant-TW")]
    [TestCase("zh-Hans-CN")]
    [TestCase("fr--CA")]
    [TestCase("fr-")]
    [TestCase("-fr")]
    [TestCase("fr-abcdefghi")]
    [TestCase("fr-CA\r\n")]
    [TestCase("fr CA")]
    [TestCase("fr_CA")]
    [TestCase("en-aaaaaaaa-aaaaaaaa-aaaaaaaa-aaaaaa")]
    [TestCase("../en-US")]
    [TestCase("en-US\r\n")]
    [TestCase("")]
    [TestCase(null)]
    public void Match_ReturnsNull_WhenTraditionalChineseOrUnsupportedOrHostile(string? tag)
    {
        // Act
        var result = Locale.Match(tag);

        // Assert
        result.ShouldBeNull();
    }

    [Test]
    public void Match_ReturnsNull_WhenTagIs300Characters()
    {
        // Act
        var result = Locale.Match(new string('a', 300));

        // Assert
        result.ShouldBeNull();
    }

    [Test]
    public void FromRequest_PrefersExplicitTag()
    {
        // Act
        var result = Locale.FromRequest("fr", "ru");

        // Assert
        result.Tag.ShouldBe("fr-FR");
    }

    [Test]
    public void FromRequest_UsesAcceptLanguageByQuality()
    {
        // Act
        var result = Locale.FromRequest(null, "de;q=1, ru;q=0.8, en;q=0.9");

        // Assert
        result.Tag.ShouldBe("en-US");
    }

    [TestCase("ru,fr", "ru-RU")]
    [TestCase("ru;q=0,fr", "fr-FR")]
    [TestCase("ru;q=0", "en-US")]
    [TestCase("en ; q=0.5", "en-US")]
    [TestCase("de;q=0.9, fr-CA;q=0.8", "fr-FR")]
    [TestCase("zh-TW;q=0.9,zh;q=0.8", "zh-Hans")]
    [TestCase("zh-TW,zh-HK", "en-US")]
    public void FromRequest_PicksByQualityThenOrder(string header, string expected)
    {
        // Act
        var result = Locale.FromRequest(null, header);

        // Assert
        result.Tag.ShouldBe(expected);
    }

    [Test]
    public void FromRequest_UsesNextAcceptableTag_WhenFirstIsTraditionalChinese()
    {
        // Act
        var result = Locale.FromRequest(null, "zh-TW,zh;q=0.9");

        // Assert
        result.Tag.ShouldBe("zh-Hans");
    }

    [Test]
    public void FromRequest_IgnoresUnsupportedExplicitTag()
    {
        // Act
        var result = Locale.FromRequest("xx", "it");

        // Assert
        result.Tag.ShouldBe("it-IT");
    }

    [Test]
    public void FromRequest_ReadsTheFirstEntries_WhenHeaderIsTooLong()
    {
        // Arrange
        var header = "ru," + new string('x', 300);

        // Act
        var result = Locale.FromRequest(null, header);

        // Assert
        header.Length.ShouldBe(303);
        result.Tag.ShouldBe("ru-RU");
    }

    [Test]
    public void FromRequest_ReturnsDefault_WhenTheMatchingEntryStartsBeyondTheLimit()
    {
        // Arrange
        var header = "de," + new string('x', 253) + ",ru";

        // Act
        var result = Locale.FromRequest(null, header);

        // Assert
        header.Length.ShouldBe(259);
        result.ShouldBe(Locale.Default);
    }

    [Test]
    public void FromRequest_DropsTheEntryCutByTheLimit()
    {
        // Arrange: the limit falls right after "fr" of "fr-CA"; reading the cut entry would give French.
        var header = new string('x', 253) + ",fr-CA";

        // Act
        var result = Locale.FromRequest(null, header);

        // Assert
        header.Length.ShouldBe(259);
        result.ShouldBe(Locale.Default);
    }

    [Test]
    public void FromRequest_KeepsTheLastEntry_WhenTheLimitFallsOnItsSeparator()
    {
        // Arrange
        var header = new string('x', 253) + ",fr,de";

        // Act
        var result = Locale.FromRequest(null, header);

        // Assert
        header.Length.ShouldBe(259);
        result.Tag.ShouldBe("fr-FR");
    }

    [Test]
    public void FromRequest_ReadsHeader_WhenItHasTheMaximumLength()
    {
        // Arrange
        var header = "fr," + new string('x', 253);

        // Act
        var result = Locale.FromRequest(null, header);

        // Assert
        header.Length.ShouldBe(256);
        result.Tag.ShouldBe("fr-FR");
    }

    [TestCase(";;q=abc")]
    [TestCase("fr;q=abc")]
    [TestCase(",,,")]
    [TestCase(null)]
    [TestCase("")]
    public void FromRequest_ReturnsDefault_WhenHeaderIsMalformedOrMissing(string? header)
    {
        // Act
        var result = Locale.FromRequest(null, header);

        // Assert
        result.ShouldBe(Locale.Default);
    }

    [Test]
    public void ToString_ReturnsTag()
    {
        // Act
        var text = Locale.Default.ToString();

        // Assert
        text.ShouldBe("en-US");
    }
}
