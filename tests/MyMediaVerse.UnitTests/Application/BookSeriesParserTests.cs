using AwesomeAssertions;
using MyMediaVerse.Application.Utilities;

namespace MyMediaVerse.UnitTests.Application
{
    /// <summary>Each row is a title as Goodreads exported it.</summary>
    [Trait("Category", "Unit")]
    public class BookSeriesParserTests
    {
        [Theory]
        [InlineData("Backstage Pass (Sinners on Tour, #1)", "Backstage Pass", "Sinners on Tour", "1")]
        [InlineData("The Golem's Eye (Bartimaeus, #2)", "The Golem's Eye", "Bartimaeus", "2")]
        [InlineData("Graveyard Shifts (Pat Wyatt #1)", "Graveyard Shifts", "Pat Wyatt", "1")]
        [InlineData("Impostors and Other Stories (The Best Weird Tales of Arthur Machen #1)",
            "Impostors and Other Stories", "The Best Weird Tales of Arthur Machen", "1")]
        [InlineData("A Dead Djinn in Cairo (Dead Djinn Universe, #0.1)", "A Dead Djinn in Cairo", "Dead Djinn Universe", "0.1")]
        [InlineData("Magician (The Riftwar Saga, #1-2)", "Magician", "The Riftwar Saga", "1-2")]
        [InlineData("Mind Dimensions (Mind Dimensions, #0.5-2)", "Mind Dimensions", "Mind Dimensions", "0.5-2")]
        [InlineData("Happy Ever After (Happy Ever After, # 1)", "Happy Ever After", "Happy Ever After", "1")]
        [InlineData("Bailing Out (Riders of Tyr #1- MC Romance)", "Bailing Out", "Riders of Tyr", "1")]
        [InlineData("Sterling (Mageri, #1; Mageriverse #1)", "Sterling", "Mageri", "1")]
        [InlineData("Halcyon (The Complex; Colony: Aqua, #1)", "Halcyon", "Colony: Aqua", "1")]
        public void Parse_ReadsTheSeriesNameAndPosition(string title, string expectedTitle, string expectedSeries, string expectedPosition)
        {
            var series = BookSeriesParser.Parse(title);

            series.Should().NotBeNull();
            series!.TitleWithoutSeries.Should().Be(expectedTitle);
            series.SeriesName.Should().Be(expectedSeries);
            series.Position.Should().Be(expectedPosition);
        }

        [Theory]
        [InlineData("Bibliophile: An Illustrated Miscellany")]
        [InlineData("Neela: Victory Song (Girls of Many Lands)")]
        [InlineData("Religion for Atheists (Blinkist Summaries)")]
        [InlineData("The Heartbreaking Letters of an Unheard Daughter (Lost Letters Book 1)")]
        [InlineData("(Untitled, #1)")]
        [InlineData("")]
        [InlineData(null)]
        public void Parse_ReturnsNull_WithoutANumberedSeriesSuffix(string? title)
        {
            BookSeriesParser.Parse(title).Should().BeNull();
        }
    }
}
