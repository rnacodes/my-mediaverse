using System;
using System.Threading.Tasks;
using AwesomeAssertions;
using MyMediaVerse.Application.Services;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.UnitTests.TestData;
using MyMediaVerse.UnitTests.TestHelpers;
using Xunit;

namespace MyMediaVerse.UnitTests.Application
{
    [Trait("Category", "Unit")]
    public class HighlightLinkMatcherTests : InMemoryDbTestBase
    {
        private Article AddArticle(string title, string? link)
        {
            var article = TestDataFactory.CreateArticle(title);
            article.Link = link;
            Context.Articles.Add(article);
            return article;
        }

        private Book AddBook(string title, string? author, int? readwiseBookId = null)
        {
            var book = new Book { Id = Guid.NewGuid(), Title = title, Author = author, ReadwiseBookId = readwiseBookId };
            Context.Books.Add(book);
            return book;
        }

        [Fact]
        public async Task ResolveAsync_ReadwiseBookId_BeatsTitleAndAuthor()
        {
            var byId = AddBook("Meditations (Annotated Edition)", "M. Aurelius", readwiseBookId: 9);
            AddBook("Meditations", "Marcus Aurelius");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "Meditations", "Marcus Aurelius", "books", readwiseBookId: 9);

            match.Book.Should().NotBeNull();
            match.Book!.Id.Should().Be(byId.Id);
        }

        [Fact]
        public async Task ResolveAsync_ReadwiseBookIdMiss_FallsBackToTitleAndAuthor()
        {
            var book = AddBook("Meditations", "Marcus Aurelius");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "meditations", "marcus aurelius", "books", readwiseBookId: 404);

            match.Book.Should().NotBeNull();
            match.Book!.Id.Should().Be(book.Id);
        }

        [Fact]
        public async Task ResolveAsync_ReadwiseBookId_DoesNotRequireCategory()
        {
            var book = AddBook("Meditations", "Marcus Aurelius", readwiseBookId: 9);
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), null, null, null, readwiseBookId: 9);

            match.Book.Should().NotBeNull();
            match.Book!.Id.Should().Be(book.Id);
        }

        [Fact]
        public async Task ResolveAsync_ArticleUrlMatch_BeatsReadwiseBookId()
        {
            var article = AddArticle("Some Post", "https://example.com/post");
            AddBook("Meditations", "Marcus Aurelius", readwiseBookId: 9);
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "https://example.com/post" }, "Meditations", "Marcus Aurelius", "books", readwiseBookId: 9);

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(article.Id);
            match.Book.Should().BeNull();
        }

        [Fact]
        public async Task ResolveAsync_ExactUrlMatch_ReturnsArticle()
        {
            var article = AddArticle("Test Article", "https://example.com/post");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "https://example.com/post" }, null, null, null);

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(article.Id);
            match.Book.Should().BeNull();
        }

        [Fact]
        public async Task ResolveAsync_UrlMatch_IsCaseInsensitive()
        {
            var article = AddArticle("Test Article", "https://EXAMPLE.com/Post");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "https://example.com/post" }, null, null, null);

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(article.Id);
        }

        [Fact]
        public async Task ResolveAsync_ProtocolMismatch_StillMatches()
        {
            // Stored with http, highlight arrives with https — the anchored
            // variant list must still find it
            var article = AddArticle("Test Article", "http://example.com/post");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "https://example.com/post" }, null, null, null);

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(article.Id);
        }

        [Fact]
        public async Task ResolveAsync_LegacyWwwAndTrailingSlash_StillMatches()
        {
            // Links stored before write-time normalization can carry www. and a
            // trailing slash — both are legitimate stored forms of the same key
            var article = AddArticle("Test Article", "https://www.example.com/post/");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "http://example.com/post" }, null, null, null);

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(article.Id);
        }

        [Fact]
        public async Task ResolveAsync_SuffixOfDifferentDomain_DoesNotMatch()
        {
            // The old unanchored EndsWith would let a lookalike domain claim the
            // highlight; the anchored variant list must not
            AddArticle("Evil Twin", "https://evil-example.com/post");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "https://example.com/post" }, null, null, null);

            match.HasMatch.Should().BeFalse();
        }

        [Fact]
        public async Task ResolveAsync_SecondCandidateUrl_IsTried()
        {
            var article = AddArticle("Test Article", "https://example.com/unique");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context,
                new[] { "https://example.com/nomatch", "https://example.com/unique" },
                null, null, null);

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(article.Id);
        }

        [Fact]
        public async Task ResolveAsync_TitleFallback_OnlyForArticleCategory()
        {
            AddArticle("Shared Title", "https://example.com/a");
            await Context.SaveChangesAsync();

            var articleMatch = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "Shared Title", null, "articles");
            var bookCategoryMatch = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "Shared Title", null, "books");

            articleMatch.Article.Should().NotBeNull();
            bookCategoryMatch.HasMatch.Should().BeFalse();
        }

        [Fact]
        public async Task ResolveAsync_TitleFallback_IsCaseInsensitive()
        {
            var article = AddArticle("The Great Gatsby", null);
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "the great gatsby", null, "ARTICLES");

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(article.Id);
        }

        [Fact]
        public async Task ResolveAsync_BookMatch_RequiresTitleAndAuthor()
        {
            var book = AddBook("Meditations", "Marcus Aurelius");
            await Context.SaveChangesAsync();

            var withAuthor = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "meditations", "MARCUS AURELIUS", "books");
            var withoutAuthor = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "meditations", null, "books");

            withAuthor.Book.Should().NotBeNull();
            withAuthor.Book!.Id.Should().Be(book.Id);
            withoutAuthor.HasMatch.Should().BeFalse();
        }

        [Fact]
        public async Task ResolveAsync_UrlMatch_TakesPrecedenceOverTitleFallback()
        {
            var byUrl = AddArticle("Different Title", "https://example.com/post");
            AddArticle("Highlight Title", null);
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "https://example.com/post" }, "Highlight Title", null, "articles");

            match.Article.Should().NotBeNull();
            match.Article!.Id.Should().Be(byUrl.Id);
        }

        [Fact]
        public async Task ResolveAsync_NoMatch_ReturnsEmpty()
        {
            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, new[] { "https://example.com/none" }, "Unknown", "Nobody", "books");

            match.HasMatch.Should().BeFalse();
            match.Article.Should().BeNull();
            match.Book.Should().BeNull();
        }
            [Theory]
        [InlineData("The Woman Warrior: Memoirs of a Girlhood Among Ghosts", "Maxine Hong Kingston", "The Woman Warrior", "Maxine Hong Kingston")]
        [InlineData("Binti (Binti, #1)", "Nnedi Okorafor", "Binti", "Nnedi Okorafor")]
        [InlineData("Sham", "Salerno, Steve", "Sham", "Steve Salerno")]
        public async Task ResolveAsync_Supplemental_MatchesLibraryBookDespiteSubtitleOrAuthorFormat(
            string bookTitle, string bookAuthor, string readwiseTitle, string readwiseAuthor)
        {
            var book = AddBook(bookTitle, bookAuthor);
            AddBook("Unrelated", "Someone Else");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), readwiseTitle, readwiseAuthor, "supplementals", readwiseBookId: 555);

            match.Book.Should().NotBeNull();
            match.Book!.Id.Should().Be(book.Id);
        }

        [Fact]
        public async Task ResolveAsync_Supplemental_ExactTitleBeatsSubtitledCopy()
        {
            var exact = AddBook("Author Identity", "Angie Mroczka");
            AddBook("Author Identity: Build Your Brand", "Angie Mroczka");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "Author Identity", "Angie Mroczka", "supplementals");

            match.Book!.Id.Should().Be(exact.Id);
        }

        [Fact]
        public async Task ResolveAsync_Supplemental_BookStoredTwice_IsNotGuessed()
        {
            AddBook("Getting Things Done: The Art of Stress-Free Productivity", "David Allen");
            AddBook("Getting Things Done: The Art of Stress-Free Productivity", "David Allen");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "Getting Things Done", "David Allen", "supplementals");

            match.HasMatch.Should().BeFalse();
        }

        [Fact]
        public async Task ResolveAsync_Supplemental_DifferentAuthor_DoesNotMatch()
        {
            AddBook("Middlesex: A Novel", "Someone Else");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "Middlesex", "Jeffrey Eugenides", "supplementals");

            match.HasMatch.Should().BeFalse();
        }

        [Fact]
        public async Task ResolveAsync_BooksCategory_MatchesAcrossASubtitle_WhenExactlyOneBookFits()
        {
            var stored = AddBook("The Woman Warrior: Memoirs of a Girlhood Among Ghosts", "Maxine Hong Kingston");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "The Woman Warrior", "Maxine Hong Kingston", "books");

            match.Book!.Id.Should().Be(stored.Id);
        }

        [Fact]
        public async Task ResolveAsync_BooksCategory_MakesNoGuess_WhenTwoBooksShareTheShortTitle()
        {
            AddBook("The Woman Warrior: Memoirs of a Girlhood Among Ghosts", "Maxine Hong Kingston");
            AddBook("The Woman Warrior: A Casebook", "Maxine Hong Kingston");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "The Woman Warrior", "Maxine Hong Kingston", "books");

            match.HasMatch.Should().BeFalse();
        }

        [Theory]
        [InlineData("Lois Lowry", "lowry")]
        [InlineData("Salerno, Steve", "salerno")]
        [InlineData("Plato and Benjamin Jowett", "plato")]
        [InlineData("Nina Amir, Christina Katz, and Chris Garrett", "amir")]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void SurnameOf_ReturnsFirstAuthorsSurname(string? author, string? expected)
        {
            HighlightLinkMatcher.SurnameOf(author).Should().Be(expected);
        }

        [Theory]
        [InlineData("Red City", "Marie Lu", "Red City", "Lu, Marie")]
        [InlineData("The Exorcist's House (The Exorcist's House, #1)", "Nick  Roberts", "The Exorcist's House", "Nick Roberts")]
        public async Task ResolveAsync_BookWrittenDifferently_LinksToTheStoredBook(
            string storedTitle, string storedAuthor, string readwiseTitle, string readwiseAuthor)
        {
            var stored = AddBook(storedTitle, storedAuthor);
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), readwiseTitle, readwiseAuthor, "books", readwiseBookId: 77);

            match.Book.Should().NotBeNull();
            match.Book!.Id.Should().Be(stored.Id);
        }

        [Fact]
        public async Task ResolveAsync_ArticleHighlights_NeverUseTheNormalizedBookMatch()
        {
            AddBook("Red City", "Marie Lu");
            await Context.SaveChangesAsync();

            var match = await HighlightLinkMatcher.ResolveAsync(
                Context, Array.Empty<string?>(), "Red City", "Lu, Marie", "articles");

            match.HasMatch.Should().BeFalse();
        }
    }
}
