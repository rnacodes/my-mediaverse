using AwesomeAssertions;
using MyMediaVerse.Application.Utilities;

namespace MyMediaVerse.UnitTests.Application
{
    /// <summary>
    /// Each row is a title or author as it was actually stored by an import or a sync.
    /// </summary>
    [Trait("Category", "Unit")]
    public class BookTextNormalizerTests
    {
        [Theory]
        [InlineData("Patrick  Logan", "Patrick Logan")]             // Goodreads double space
        [InlineData("Heather    Graham", "Heather Graham")]
        [InlineData("Lu, Marie", "Marie Lu")]                       // Kindle "Last, First"
        [InlineData("Brown, Gareth", "Gareth Brown")]
        [InlineData("Robb, J. D.", "J. D. Robb")]
        [InlineData("Neil Gaiman, Terry Pratchett", "Neil Gaiman")] // author list, not "Last, First"
        [InlineData("Stephen King and Peter Straub", "Stephen King")]
        [InlineData("Plato & Benjamin Jowett", "Plato")]
        [InlineData("Martin Luther King, Jr.", "Martin Luther King")]
        [InlineData("Blinkist", "Blinkist")]
        public void PrimaryAuthor_ReturnsFirstAuthorInReadingOrder(string author, string expected)
        {
            BookTextNormalizer.PrimaryAuthor(author).Should().Be(expected);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Unknown Author")]
        public void AuthorKeys_AreEmpty_WithoutAUsableAuthor(string? author)
        {
            BookTextNormalizer.PrimaryAuthor(author).Should().BeNull();
            BookTextNormalizer.AuthorKey(author).Should().BeEmpty();
            BookTextNormalizer.SurnameKey(author).Should().BeEmpty();
            BookTextNormalizer.SurnameForSearch(author).Should().BeNull();
        }

        [Theory]
        [InlineData("J.D. Robb", "jdrobb")]
        [InlineData("J. D. Robb", "jdrobb")]
        [InlineData("Robb, J.D.", "jdrobb")]
        [InlineData("JD  Robb", "jdrobb")]
        [InlineData("Charlotte Brontë", "charlottebronte")]
        public void AuthorKey_IgnoresInitialStyleSpacingOrderAndAccents(string author, string expected)
        {
            BookTextNormalizer.AuthorKey(author).Should().Be(expected);
        }

        [Theory]
        [InlineData("Marie Lu", "lu")]
        [InlineData("Lu, Marie", "lu")]
        [InlineData("Nick  Roberts", "roberts")]
        [InlineData("Tim O'Reilly", "oreilly")]
        [InlineData("Martin Luther King Jr.", "king")]
        [InlineData("Neil Gaiman, Terry Pratchett", "gaiman")]
        public void SurnameKey_ReturnsTheFirstAuthorsSurname(string author, string expected)
        {
            BookTextNormalizer.SurnameKey(author).Should().Be(expected);
        }

        [Theory]
        [InlineData("Identity (Eyes Wide Open, #1)", "identity")]
        [InlineData("Graveyard Shifts (Pat Wyatt #1)", "graveyardshifts")]
        [InlineData("The Exorcist's House (The Exorcist's House, #1)", "theexorcistshouse")]
        [InlineData("The Pathless Path: Imagining a New Story For Work and Life (The Pathless Path Collection Book 1)",
            "thepathlesspathimagininganewstoryforworkandlife")]
        [InlineData("Scrappy Rough Draft (Creative Academy Guides for Writers 1)", "scrappyroughdraft")]
        [InlineData("Hell:  The Possession and Exorcism of Cassie Stevens", "hellthepossessionandexorcismofcassiestevens")]
        [InlineData("The_Curse_of_Xanadu", "thecurseofxanadu")]
        public void TitleKey_DropsTheSeriesSuffixSpacingAndPunctuation(string title, string expected)
        {
            BookTextNormalizer.TitleKey(title).Should().Be(expected);
        }

        [Theory]
        [InlineData("Pragmatic Thinking and Learning (Pragmatic Programmers)", "pragmaticthinkingandlearningpragmaticprogrammers")]
        [InlineData("It (2017)", "it2017")]
        [InlineData("(Untitled #1)", "untitled1")]
        public void TitleKey_KeepsParenthesesThatAreNotASeriesSuffix(string title, string expected)
        {
            BookTextNormalizer.TitleKey(title).Should().Be(expected);
        }

        [Theory]
        [InlineData("Deep Work: Rules for Focused Success in a Distracted World", "deepwork")]
        [InlineData("The Pathless Path: Imagining a New Story (The Pathless Path Collection Book 1)", "thepathlesspath")]
        [InlineData("Deep Work", "deepwork")]
        [InlineData(": Odd Title", "oddtitle")]
        public void ShortTitleKey_DropsTheSubtitle(string title, string expected)
        {
            BookTextNormalizer.ShortTitleKey(title).Should().Be(expected);
        }
    }
}
