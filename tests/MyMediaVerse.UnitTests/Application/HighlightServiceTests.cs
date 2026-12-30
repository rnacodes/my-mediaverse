using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using MyMediaVerse.Application.Services;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Application.Interfaces;
using MyMediaVerse.DTOs;
using MyMediaVerse.Shared.DTOs.Readwise;
using MyMediaVerse.Shared.Interfaces;
using MyMediaVerse.UnitTests.TestData;
using MyMediaVerse.UnitTests.TestHelpers;
using Xunit;

namespace MyMediaVerse.UnitTests.Application
{
    [Trait("Category", "Unit")]
    public class HighlightServiceTests : InMemoryDbTestBase
    {
        private readonly IReadwiseApiClient _mockReadwiseClient;
        private readonly ITypesenseService _mockTypesenseService;
        private readonly ILogger<HighlightService> _mockLogger;
        private readonly HighlightService _service;

        public HighlightServiceTests()
        {
            _mockReadwiseClient = Substitute.For<IReadwiseApiClient>();
            _mockTypesenseService = Substitute.For<ITypesenseService>();
            _mockLogger = Substitute.For<ILogger<HighlightService>>();

            _service = new HighlightService(Context, _mockReadwiseClient, _mockTypesenseService, _mockLogger);
        }

        [Fact]
        public async Task GetHighlightByIdAsync_ValidId_ReturnsHighlight()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            var highlight = new Highlight
            {
                Id = highlightId,
                Text = "Test highlight text",
                ReadwiseId = 123
            };

            Context.Highlights.Add(highlight);
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.GetHighlightByIdAsync(highlightId);

            // Assert
            result.Should().NotBeNull();
            result.Id.Should().Be(highlightId);
            result.Text.Should().Be("Test highlight text");
        }

        [Fact]
        public async Task GetHighlightsByArticleIdAsync_ValidArticleId_ReturnsHighlights()
        {
            // Arrange
            var articleId = Guid.NewGuid();
            var highlights = new List<Highlight>
            {
                new Highlight { Id = Guid.NewGuid(), ArticleId = articleId, Text = "Highlight 1", ReadwiseId = 1 },
                new Highlight { Id = Guid.NewGuid(), ArticleId = articleId, Text = "Highlight 2", ReadwiseId = 2 }
            };

            Context.Highlights.AddRange(highlights);
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.GetHighlightsByArticleIdAsync(articleId);

            // Assert
            result.Should().HaveCount(2);
            result.Should().AllSatisfy(h => h.ArticleId.Should().Be(articleId));
        }

        [Fact]
        public async Task GetHighlightsByBookIdAsync_ValidBookId_ReturnsHighlights()
        {
            // Arrange
            var bookId = Guid.NewGuid();
            var highlights = new List<Highlight>
            {
                new Highlight { Id = Guid.NewGuid(), BookId = bookId, Text = "Book Highlight 1", ReadwiseId = 1 },
                new Highlight { Id = Guid.NewGuid(), BookId = bookId, Text = "Book Highlight 2", ReadwiseId = 2 },
                new Highlight { Id = Guid.NewGuid(), BookId = bookId, Text = "Book Highlight 3", ReadwiseId = 3 }
            };

            Context.Highlights.AddRange(highlights);
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.GetHighlightsByBookIdAsync(bookId);

            // Assert
            result.Should().HaveCount(3);
            result.Should().AllSatisfy(h => h.BookId.Should().Be(bookId));
        }

        [Fact]
        public async Task GetHighlightsByTagAsync_ValidTag_ReturnsMatchingHighlights()
        {
            // Arrange
            var tag = "important";
            var highlights = new List<Highlight>
            {
                new Highlight { Id = Guid.NewGuid(), Text = "Tagged highlight", Tags = "important,review", ReadwiseId = 1 },
                new Highlight { Id = Guid.NewGuid(), Text = "Another tagged highlight", Tags = "important", ReadwiseId = 2 },
                new Highlight { Id = Guid.NewGuid(), Text = "Untagged highlight", Tags = "", ReadwiseId = 3 }
            };

            Context.Highlights.AddRange(highlights);
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.GetHighlightsByTagAsync(tag);

            // Assert
            result.Should().HaveCount(2);
            result.Should().AllSatisfy(h => h.Tags.Should().Contain(tag));
        }

        [Fact]
        public async Task GetHighlightsByTagAsync_MatchesWholeTagsOnly_NotSubstrings()
        {
            // Arrange — "art" must not match "articles" or "cart"
            Context.Highlights.AddRange(
                new Highlight { Id = Guid.NewGuid(), Text = "Substring trap", Tags = "articles", ReadwiseId = 10 },
                new Highlight { Id = Guid.NewGuid(), Text = "Suffix trap", Tags = "cart,design", ReadwiseId = 11 },
                new Highlight { Id = Guid.NewGuid(), Text = "Exact match", Tags = "art", ReadwiseId = 12 });
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.GetHighlightsByTagAsync("art");

            // Assert
            result.Should().ContainSingle().Which.Text.Should().Be("Exact match");
        }

        [Theory]
        [InlineData("first", "first,middle,last")]  // first position
        [InlineData("middle", "first,middle,last")] // middle position
        [InlineData("last", "first,middle,last")]   // last position
        [InlineData("only", "only")]                // single tag
        public async Task GetHighlightsByTagAsync_MatchesTagInAnyPosition(string tag, string storedTags)
        {
            // Arrange
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), Text = "Positional", Tags = storedTags, ReadwiseId = 20 });
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.GetHighlightsByTagAsync(tag);

            // Assert
            result.Should().ContainSingle();
        }

        [Fact]
        public async Task GetHighlightsByTagAsync_NormalizesCaseAndWhitespace()
        {
            // Arrange — stored tags are lowercase; lookups may arrive messy
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), Text = "Cased", Tags = "stoicism", ReadwiseId = 21 });
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.GetHighlightsByTagAsync("  Stoicism ");

            // Assert
            result.Should().ContainSingle();
        }

        [Fact]
        public async Task CreateHighlightAsync_ValidData_CreatesHighlight()
        {
            // Arrange
            var createDto = new CreateHighlightDto
            {
                Text = "New highlight",
                Note = "Test note",
                Tags = new List<string> { "test" }
            };

            // Act
            var result = await _service.CreateHighlightAsync(createDto);

            // Assert
            result.Should().NotBeNull();
            result.Text.Should().Be("New highlight");
            result.Note.Should().Be("Test note");
            
            var dbHighlight = await Context.Highlights.FindAsync(result.Id);
            dbHighlight.Should().NotBeNull();
        }

        [Fact]
        public async Task UpdateHighlightAsync_ValidData_UpdatesHighlight()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            var existingHighlight = new Highlight
            {
                Id = highlightId,
                Text = "Original text",
                Note = "Original note",
                ReadwiseId = 123
            };

            Context.Highlights.Add(existingHighlight);
            await Context.SaveChangesAsync();

            var updateDto = new UpdateHighlightDto
            {
                Text = "Updated text",
                Note = "Updated note"
            };

            // Act
            var result = await _service.UpdateHighlightAsync(highlightId, updateDto);

            // Assert
            result.Should().NotBeNull();
            result.Text.Should().Be("Updated text");
            result.Note.Should().Be("Updated note");

            var dbHighlight = await Context.Highlights.FindAsync(highlightId);
            dbHighlight.Should().NotBeNull();
            dbHighlight.Text.Should().Be("Updated text");
        }

        [Fact]
        public async Task UpdateHighlightAsync_PartialUpdate_LeavesOmittedFieldsUnchanged()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            var articleId = Guid.NewGuid();
            Context.Highlights.Add(new Highlight
            {
                Id = highlightId,
                Text = "Original text",
                Note = "Original note",
                Title = "Original Title",
                Author = "Original Author",
                Tags = "philosophy,stoicism",
                ArticleId = articleId,
                ReadwiseId = 123
            });
            await Context.SaveChangesAsync();

            // Act — only the note is sent; everything else must survive
            var result = await _service.UpdateHighlightAsync(highlightId, new UpdateHighlightDto
            {
                Note = "New note"
            });

            // Assert
            result.Note.Should().Be("New note");
            result.Text.Should().Be("Original text");
            result.Title.Should().Be("Original Title");
            result.Author.Should().Be("Original Author");
            result.Tags.Should().Be("philosophy,stoicism");
            result.ArticleId.Should().Be(articleId);
        }

        [Fact]
        public async Task UpdateHighlightAsync_EmptyTagList_ClearsTags()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            Context.Highlights.Add(new Highlight
            {
                Id = highlightId,
                Text = "Text",
                Tags = "philosophy,stoicism"
            });
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.UpdateHighlightAsync(highlightId, new UpdateHighlightDto
            {
                Tags = new List<string>()
            });

            // Assert
            result.Tags.Should().BeNull();
        }

        [Fact]
        public async Task UpdateHighlightAsync_EmptyText_Throws()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            Context.Highlights.Add(new Highlight { Id = highlightId, Text = "Text" });
            await Context.SaveChangesAsync();

            // Act & Assert
            await _service.Invoking(s => s.UpdateHighlightAsync(highlightId, new UpdateHighlightDto { Text = "   " }))
                .Should().ThrowAsync<ArgumentException>();
        }

        [Fact]
        public async Task UpdateHighlightAsync_MetadataFields_AreUpdatedAndNormalized()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            Context.Highlights.Add(new Highlight { Id = highlightId, Text = "Text" });
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.UpdateHighlightAsync(highlightId, new UpdateHighlightDto
            {
                Title = "New Title",
                Author = "New Author",
                Category = "Books",
                Tags = new List<string> { " Philosophy ", "STOICISM" }
            });

            // Assert
            result.Title.Should().Be("New Title");
            result.Author.Should().Be("New Author");
            result.Category.Should().Be("books");
            result.Tags.Should().Be("philosophy,stoicism");
        }

        [Fact]
        public async Task SetHighlightLinkAsync_ToBook_SetsBookAndClearsArticle()
        {
            // Arrange
            var article = new Article { Id = Guid.NewGuid(), Title = "Article" };
            var book = new Book { Id = Guid.NewGuid(), Title = "Book", Author = "Author" };
            var highlightId = Guid.NewGuid();
            Context.Articles.Add(article);
            Context.Books.Add(book);
            Context.Highlights.Add(new Highlight { Id = highlightId, Text = "Text", ArticleId = article.Id });
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.SetHighlightLinkAsync(highlightId, null, book.Id);

            // Assert
            result.BookId.Should().Be(book.Id);
            result.ArticleId.Should().BeNull();
        }

        [Fact]
        public async Task SetHighlightLinkAsync_BothTargets_Throws()
        {
            // Act & Assert
            await _service.Invoking(s => s.SetHighlightLinkAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()))
                .Should().ThrowAsync<ArgumentException>();
        }

        [Fact]
        public async Task SetHighlightLinkAsync_NoTargets_Unlinks()
        {
            // Arrange
            var article = new Article { Id = Guid.NewGuid(), Title = "Article" };
            var highlightId = Guid.NewGuid();
            Context.Articles.Add(article);
            Context.Highlights.Add(new Highlight { Id = highlightId, Text = "Text", ArticleId = article.Id });
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.SetHighlightLinkAsync(highlightId, null, null);

            // Assert
            result.ArticleId.Should().BeNull();
            result.BookId.Should().BeNull();
        }

        [Fact]
        public async Task SetHighlightLinkAsync_MissingTarget_Throws()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            Context.Highlights.Add(new Highlight { Id = highlightId, Text = "Text" });
            await Context.SaveChangesAsync();

            // Act & Assert
            await _service.Invoking(s => s.SetHighlightLinkAsync(highlightId, null, Guid.NewGuid()))
                .Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task DeleteHighlightAsync_ValidId_DeletesHighlight()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            var highlight = new Highlight { Id = highlightId, Text = "To be deleted", ReadwiseId = 123 };

            Context.Highlights.Add(highlight);
            await Context.SaveChangesAsync();

            // Act
            var result = await _service.DeleteHighlightAsync(highlightId);

            // Assert
            result.Should().BeTrue();
            
            var dbHighlight = await Context.Highlights.FindAsync(highlightId);
            dbHighlight.Should().BeNull();
        }

        [Fact]
        public async Task DeleteHighlightAsync_InvalidId_ReturnsFalse()
        {
            // Arrange
            // No data

            // Act
            var result = await _service.DeleteHighlightAsync(Guid.NewGuid());

            // Assert
            result.Should().BeFalse();
            await _mockTypesenseService.DidNotReceive().DeleteHighlightAsync(Arg.Any<Guid>());
        }

        [Fact]
        public async Task BulkDeleteHighlightsAsync_DeletesOnlyMatchingIds_AndCleansIndex()
        {
            // Arrange — two to delete, one unknown id, one bystander
            var keep = new Highlight { Id = Guid.NewGuid(), Text = "Keep me", ReadwiseId = 200 };
            var doomedA = new Highlight { Id = Guid.NewGuid(), Text = "Doomed A", ReadwiseId = 201 };
            var doomedB = new Highlight { Id = Guid.NewGuid(), Text = "Doomed B", ReadwiseId = 202 };
            Context.Highlights.AddRange(keep, doomedA, doomedB);
            await Context.SaveChangesAsync();

            // Act — unknown ids are skipped, not errors
            var deletedCount = await _service.BulkDeleteHighlightsAsync(
                new List<Guid> { doomedA.Id, doomedB.Id, Guid.NewGuid() });

            // Assert
            deletedCount.Should().Be(2);
            (await Context.Highlights.CountAsync()).Should().Be(1);
            (await Context.Highlights.SingleAsync()).Id.Should().Be(keep.Id);
            await _mockTypesenseService.Received(1).DeleteHighlightAsync(doomedA.Id);
            await _mockTypesenseService.Received(1).DeleteHighlightAsync(doomedB.Id);
            await _mockTypesenseService.DidNotReceive().DeleteHighlightAsync(keep.Id);
        }

        [Fact]
        public async Task BulkDeleteHighlightsAsync_NoMatches_ReturnsZero()
        {
            var deletedCount = await _service.BulkDeleteHighlightsAsync(new List<Guid> { Guid.NewGuid() });

            deletedCount.Should().Be(0);
            await _mockTypesenseService.DidNotReceive().DeleteHighlightAsync(Arg.Any<Guid>());
        }

        [Fact]
        public async Task BulkDeleteHighlightsAsync_SearchIndexFailure_StillDeletesRows()
        {
            var doomed = new Highlight { Id = Guid.NewGuid(), Text = "Doomed", ReadwiseId = 203 };
            Context.Highlights.Add(doomed);
            await Context.SaveChangesAsync();
            _mockTypesenseService.DeleteHighlightAsync(Arg.Any<Guid>())
                .ThrowsAsync(new HttpRequestException("typesense unreachable"));

            var deletedCount = await _service.BulkDeleteHighlightsAsync(new List<Guid> { doomed.Id });

            deletedCount.Should().Be(1);
            (await Context.Highlights.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task DeleteHighlightAsync_RemovesSearchDocumentBestEffort()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            Context.Highlights.Add(new Highlight { Id = highlightId, Text = "Indexed", ReadwiseId = 124 });
            await Context.SaveChangesAsync();

            // Act
            await _service.DeleteHighlightAsync(highlightId);

            // Assert
            await _mockTypesenseService.Received(1).DeleteHighlightAsync(highlightId);
        }

        [Fact]
        public async Task DeleteHighlightAsync_SearchIndexFailure_StillDeletesRow()
        {
            // Arrange — Typesense being down must not block the DB delete
            var highlightId = Guid.NewGuid();
            Context.Highlights.Add(new Highlight { Id = highlightId, Text = "Indexed", ReadwiseId = 125 });
            await Context.SaveChangesAsync();
            _mockTypesenseService.DeleteHighlightAsync(Arg.Any<Guid>())
                .ThrowsAsync(new HttpRequestException("typesense unreachable"));

            // Act
            var result = await _service.DeleteHighlightAsync(highlightId);

            // Assert
            result.Should().BeTrue();
            (await Context.Highlights.FindAsync(highlightId)).Should().BeNull();
        }

        [Fact]
        public async Task CleanAllHighlightTextAsync_PagesThroughTheWholeTable()
        {
            // Arrange — more rows than one 200-row page, dirty rows scattered across pages
            for (var i = 0; i < 205; i++)
            {
                Context.Highlights.Add(new Highlight
                {
                    Id = Guid.NewGuid(),
                    ReadwiseId = 1000 + i,
                    Text = i % 100 == 0 ? "<div>dirty text</div>" : $"clean text {i}"
                });
            }
            await Context.SaveChangesAsync();

            // Act
            var cleanedCount = await _service.CleanAllHighlightTextAsync();

            // Assert — rows 0, 100, and 200 were dirty; 200 sits on the second page
            cleanedCount.Should().Be(3);
            (await Context.Highlights.CountAsync(h => h.Text.Contains("<div>"))).Should().Be(0);
            (await Context.Highlights.CountAsync()).Should().Be(205);
        }

        [Fact]
        public async Task SyncHighlightsFromReadwiseAsync_ClientThrows_ReportsFailure()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .ThrowsAsync(new UnauthorizedAccessException("Readwise API token is invalid or expired."));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert — an API failure must not look like a successful empty sync
            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Contain("invalid or expired");
            result.CreatedCount.Should().Be(0);
            result.UpdatedCount.Should().Be(0);
        }

        [Fact]
        public async Task SyncHighlightsFromReadwiseAsync_EmptyExport_SucceedsWithoutWarning()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(new ReadwiseExportResponse());

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.Success.Should().BeTrue();
            result.WarningMessage.Should().BeNull();
            result.CreatedCount.Should().Be(0);
        }

        [Fact]
        public async Task SyncHighlightsFromReadwiseAsync_ImportsHighlightsFromExport()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            var page = new ReadwiseExportResponse
            {
                nextPageCursor = null,
                results = new List<ReadwiseExportBookDto>
                {
                    new ReadwiseExportBookDto
                    {
                        user_book_id = 7,
                        title = "Sync Book",
                        author = "Sync Author",
                        category = "books",
                        highlights = new List<ReadwiseExportHighlightDto>
                        {
                            new ReadwiseExportHighlightDto { id = 42, text = "Synced highlight" }
                        }
                    }
                }
            };
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(page);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.Success.Should().BeTrue();
            result.CreatedCount.Should().Be(1);
            result.WarningMessage.Should().BeNull();
            var saved = await Context.Highlights.SingleAsync(h => h.ReadwiseId == 42);
            saved.Text.Should().Be("Synced highlight");
            saved.Title.Should().Be("Sync Book");
        }

        [Fact]
        public async Task SyncHighlightsFromReadwiseAsync_LinksBookHighlightOnCreate()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            var book = new Book { Id = Guid.NewGuid(), Title = "Meditations", Author = "Marcus Aurelius" };
            Context.Books.Add(book);
            await Context.SaveChangesAsync();

            var page = new ReadwiseExportResponse
            {
                results = new List<ReadwiseExportBookDto>
                {
                    new ReadwiseExportBookDto
                    {
                        user_book_id = 9,
                        title = "MEDITATIONS",
                        author = "marcus aurelius",
                        category = "books",
                        highlights = new List<ReadwiseExportHighlightDto>
                        {
                            new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" }
                        }
                    }
                }
            };
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(page);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.LinkedCount.Should().Be(1);
            var saved = await Context.Highlights.SingleAsync(h => h.ReadwiseId == 77);
            saved.BookId.Should().Be(book.Id);
        }

        private static ReadwiseExportResponse SinglePage(params ReadwiseExportBookDto[] books) =>
            new() { nextPageCursor = null, results = books.ToList() };

        private static ReadwiseExportBookDto BookSource(
            int userBookId, string title, string? author, params ReadwiseExportHighlightDto[] highlights) =>
            new()
            {
                user_book_id = userBookId,
                title = title,
                author = author,
                category = "books",
                highlights = highlights.ToList()
            };

        private static ReadwiseExportBookDto ClippingsSource(
            int userBookId, string title, string? author, params ReadwiseExportHighlightDto[] highlights)
        {
            var source = BookSource(userBookId, title, author, highlights);
            source.source = "clippings";
            return source;
        }

        private Article AddArticle(string title, string? author = null)
        {
            var article = TestDataFactory.CreateArticle(title);
            article.Author = author;
            Context.Articles.Add(article);
            return article;
        }

        private async Task<HighlightSyncResultDto> SyncSinglePageAsync(params ReadwiseExportBookDto[] sources)
        {
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(sources));
            return await _service.SyncHighlightsFromReadwiseAsync();
        }

        [Fact]
        public async Task SyncHighlights_Clippings_FollowsItsEarlierHighlightsToARenamedArticle()
        {
            // Arrange — the article was renamed by hand, so its title no longer matches the clippings title
            var article = AddArticle("Apollo 11 Flight Journal");
            Context.Highlights.Add(new Highlight
            {
                Id = Guid.NewGuid(), ReadwiseId = 500, Text = "Earlier", ReadwiseBookId = 31, ArticleId = article.Id
            });
            await Context.SaveChangesAsync();

            // Act
            var result = await SyncSinglePageAsync(ClippingsSource(31, "Apollo_Flight_Journal__nasa.gov", "nasa.gov",
                new ReadwiseExportHighlightDto { id = 501, text = "New one" }));

            // Assert
            result.StubBooksCreatedCount.Should().Be(0);
            result.StubBooksForReview.Should().BeEmpty();
            (await Context.Books.CountAsync()).Should().Be(0);
            (await Context.Highlights.SingleAsync(h => h.ReadwiseId == 501)).ArticleId.Should().Be(article.Id);
        }

        [Fact]
        public async Task SyncHighlights_Clippings_FollowsItsEarlierHighlightsToABook_EvenWhenAStubHoldsTheReadwiseId()
        {
            // Arrange — highlights were moved by hand from the stub to the real book
            var stub = new Book { Id = Guid.NewGuid(), Title = "Red City", Author = "Lu, Marie", ReadwiseBookId = 32 };
            var real = new Book { Id = Guid.NewGuid(), Title = "Red City: A Novel of the New Alchemists", Author = "M. Lu" };
            Context.Books.AddRange(stub, real);
            Context.Highlights.Add(new Highlight
            {
                Id = Guid.NewGuid(), ReadwiseId = 510, Text = "Earlier", ReadwiseBookId = 32, BookId = real.Id
            });
            await Context.SaveChangesAsync();

            // Act
            var result = await SyncSinglePageAsync(ClippingsSource(32, "Red City", "Lu, Marie",
                new ReadwiseExportHighlightDto { id = 511, text = "New one" }));

            // Assert
            result.StubBooksCreatedCount.Should().Be(0);
            (await Context.Highlights.SingleAsync(h => h.ReadwiseId == 511)).BookId.Should().Be(real.Id);
        }

        [Fact]
        public async Task SyncHighlights_Clippings_LinksToTheOneArticleWithTheSameTitle_AndCreatesNoStub()
        {
            // Arrange — Kindle rewrites the title with underscores and drops punctuation
            var article = AddArticle("How to annotate literally everything | beepb00p", "beepb00p");
            AddArticle("Something else entirely");
            await Context.SaveChangesAsync();

            // Act
            var result = await SyncSinglePageAsync(ClippingsSource(33, "How_to_annotate_literally_everything__beepb00p", "beepb00p.xyz",
                new ReadwiseExportHighlightDto { id = 520, text = "Annotate" }));

            // Assert
            result.StubBooksCreatedCount.Should().Be(0);
            result.StubBooksForReview.Should().BeEmpty();
            result.LinkedCount.Should().Be(1);
            (await Context.Books.CountAsync()).Should().Be(0);
            (await Context.Highlights.SingleAsync()).ArticleId.Should().Be(article.Id);
        }

        [Fact]
        public async Task SyncHighlights_Clippings_TwoArticlesShareTheTitle_TheAuthorDecides()
        {
            // Arrange
            AddArticle("Promnesia: a journey in fixing browser history", "Someone Else");
            var byAuthor = AddArticle("Promnesia: a journey in fixing browser history", "Dmitrii Gerasimov");
            await Context.SaveChangesAsync();

            // Act
            var result = await SyncSinglePageAsync(ClippingsSource(34, "Promnesia a journey in fixing browser history", "Gerasimov, Dmitrii",
                new ReadwiseExportHighlightDto { id = 530, text = "History" }));

            // Assert
            result.StubBooksCreatedCount.Should().Be(0);
            (await Context.Highlights.SingleAsync()).ArticleId.Should().Be(byAuthor.Id);
        }

        [Fact]
        public async Task SyncHighlights_Clippings_TwoArticlesShareTheTitle_NoAuthorMatch_MakesNoGuess()
        {
            // Arrange
            AddArticle("Promnesia: a journey in fixing browser history", "Someone Else");
            AddArticle("Promnesia: a journey in fixing browser history", "Another Person");
            await Context.SaveChangesAsync();

            // Act
            var result = await SyncSinglePageAsync(ClippingsSource(35, "Promnesia a journey in fixing browser history", "beepb00p.xyz",
                new ReadwiseExportHighlightDto { id = 540, text = "History" }));

            // Assert — falls through to a stub that is reported for review
            result.StubBooksCreatedCount.Should().Be(1);
            result.StubBooksForReview.Should().ContainSingle();
            (await Context.Highlights.SingleAsync()).ArticleId.Should().BeNull();
        }

        [Fact]
        public async Task SyncHighlights_Clippings_UnmatchedStubIsMarkedForReview_AndASecondSyncAddsNothing()
        {
            // Act
            var first = await SyncSinglePageAsync(ClippingsSource(36, "A Personal Document", "Someone",
                new ReadwiseExportHighlightDto { id = 550, text = "First" }));

            // Assert — the stub carries the mark and its reason
            var stub = await Context.Books.SingleAsync();
            stub.EnrichmentOutcome.Should().Be(EnrichmentOutcome.NeedsReview);
            stub.EnrichmentOutcomeReason.Should().Be(HighlightService.ClippingsStubReviewReason);
            first.StubBooksForReview.Single().Id.Should().Be(stub.Id);

            // Act — the same source arrives again with one more highlight
            var second = await SyncSinglePageAsync(ClippingsSource(36, "A Personal Document", "Someone",
                new ReadwiseExportHighlightDto { id = 551, text = "Second" }));

            // Assert — no second stub, nothing listed again, the mark stays
            second.StubBooksCreatedCount.Should().Be(0);
            second.StubBooksForReview.Should().BeEmpty();
            (await Context.Books.SingleAsync()).EnrichmentOutcome.Should().Be(EnrichmentOutcome.NeedsReview);
            (await Context.Highlights.CountAsync(h => h.BookId == stub.Id)).Should().Be(2);
        }

        [Fact]
        public async Task SyncHighlights_BookStubFromAnotherSource_IsNotMarkedForReview()
        {
            // Act — a Kindle book that is not in the library yet
            var result = await SyncSinglePageAsync(BookSource(37, "An Ordinary Kindle Book", "Jane Writer",
                new ReadwiseExportHighlightDto { id = 560, text = "Kindle" }));

            // Assert
            result.StubBooksCreatedCount.Should().Be(1);
            result.StubBooksForReview.Should().BeEmpty();
            (await Context.Books.SingleAsync()).EnrichmentOutcome.Should().BeNull();
        }

        [Fact]
        public async Task SyncHighlights_Clippings_ShortTitle_NeverMatchesAnArticle()
        {
            // Arrange — the real junk row: title "The", author "Complete"
            AddArticle("The");
            await Context.SaveChangesAsync();

            // Act
            var result = await SyncSinglePageAsync(ClippingsSource(36, "The", "Complete",
                new ReadwiseExportHighlightDto { id = 550, text = "Skills" }));

            // Assert
            var stub = await Context.Books.SingleAsync();
            result.StubBooksCreatedCount.Should().Be(1);
            result.StubBooksForReviewCount.Should().Be(1);
            var review = result.StubBooksForReview.Single();
            review.Id.Should().Be(stub.Id);
            review.Title.Should().Be("The");
            review.Author.Should().Be("Complete");
            review.ReadwiseBookId.Should().Be(36);
            (await Context.Highlights.SingleAsync()).BookId.Should().Be(stub.Id);
        }

        [Fact]
        public async Task SyncHighlights_Clippings_MatchesAStoredBook_BeforeLookingAtArticles()
        {
            // Arrange — a real book and an article share the title
            var book = new Book { Id = Guid.NewGuid(), Title = "The Society of Unknowable Objects", Author = "Gareth Brown" };
            Context.Books.Add(book);
            AddArticle("The Society of Unknowable Objects");
            await Context.SaveChangesAsync();

            // Act
            var result = await SyncSinglePageAsync(ClippingsSource(37, "The Society of Unknowable Objects", "Brown, Gareth",
                new ReadwiseExportHighlightDto { id = 560, text = "Objects" }));

            // Assert
            result.StubBooksCreatedCount.Should().Be(0);
            (await Context.Highlights.SingleAsync()).BookId.Should().Be(book.Id);
            (await Context.Books.SingleAsync()).ReadwiseBookId.Should().Be(37);
        }

        [Fact]
        public async Task SyncHighlights_NonClippingsBookSource_NeverMatchesAnArticleByTitle_AndIsNotReportedForReview()
        {
            // Arrange
            AddArticle("How to annotate literally everything");
            await Context.SaveChangesAsync();

            var source = BookSource(38, "How to annotate literally everything", "beepb00p",
                new ReadwiseExportHighlightDto { id = 570, text = "Annotate" });
            source.source = "kindle";

            // Act
            var result = await SyncSinglePageAsync(source);

            // Assert
            result.StubBooksCreatedCount.Should().Be(1);
            result.StubBooksForReview.Should().BeEmpty();
            (await Context.Highlights.SingleAsync()).ArticleId.Should().BeNull();
        }

        [Fact]
        public async Task SyncHighlights_LinksBookByReadwiseBookId_BeforeTitleAndAuthor()
        {
            // Arrange — the local book was renamed; only the id still identifies it
            _service.ExportPageDelayMs = 0;
            var book = new Book { Id = Guid.NewGuid(), Title = "Meditations (Annotated)", Author = "M. Aurelius", ReadwiseBookId = 9 };
            Context.Books.Add(book);
            await Context.SaveChangesAsync();

            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                BookSource(9, "Meditations", "Marcus Aurelius",
                    new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" })));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.LinkedCount.Should().Be(1);
            result.StubBooksCreatedCount.Should().Be(0);
            (await Context.Highlights.SingleAsync(h => h.ReadwiseId == 77)).BookId.Should().Be(book.Id);
            (await Context.Books.CountAsync()).Should().Be(1);
        }

        [Fact]
        public async Task SyncHighlights_TitleAndAuthorMatch_FillsReadwiseBookIdOnBook()
        {
            // Arrange — a Goodreads-imported book with no Readwise id yet
            _service.ExportPageDelayMs = 0;
            var book = new Book { Id = Guid.NewGuid(), Title = "Meditations", Author = "Marcus Aurelius" };
            Context.Books.Add(book);
            await Context.SaveChangesAsync();

            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                BookSource(9, "MEDITATIONS", "marcus aurelius",
                    new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" })));

            // Act
            await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            (await Context.Books.SingleAsync()).ReadwiseBookId.Should().Be(9);
        }

        [Fact]
        public async Task SyncHighlights_NoLocalBook_CreatesStubAndLinks()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                new ReadwiseExportBookDto
                {
                    user_book_id = 9,
                    title = "Meditations",
                    author = "Marcus Aurelius",
                    category = "books",
                    asin = "B00ABC1234",
                    cover_image_url = "https://images.example.com/meditations.jpg",
                    source_url = "https://readwise.io/books/9",
                    highlights = new List<ReadwiseExportHighlightDto>
                    {
                        new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" },
                        new ReadwiseExportHighlightDto { id = 78, text = "Amor fati" }
                    }
                }));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.Success.Should().BeTrue();
            result.StubBooksCreatedCount.Should().Be(1);
            result.CreatedCount.Should().Be(2);
            result.LinkedCount.Should().Be(2);

            var stub = await Context.Books.SingleAsync();
            stub.Title.Should().Be("Meditations");
            stub.Author.Should().Be("Marcus Aurelius");
            stub.ReadwiseBookId.Should().Be(9);
            stub.ASIN.Should().Be("B00ABC1234");
            stub.Thumbnail.Should().Be("https://images.example.com/meditations.jpg");
            stub.Link.Should().Be("https://readwise.io/books/9");
            stub.MediaType.Should().Be(MediaType.Book);
            stub.Status.Should().Be(Status.Completed);
            stub.Format.Should().Be(BookFormat.Digital);

            var highlights = await Context.Highlights.ToListAsync();
            highlights.Should().HaveCount(2);
            highlights.Should().OnlyContain(h => h.BookId == stub.Id);
        }

        [Fact]
        public async Task SyncHighlights_StubWithoutAuthor_UsesUnknownAuthor()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                BookSource(9, "Anonymous Pamphlet", null,
                    new ReadwiseExportHighlightDto { id = 77, text = "Text" })));

            // Act
            await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            (await Context.Books.SingleAsync()).Author.Should().Be("Unknown Author");
        }

        [Fact]
        public async Task SyncHighlights_SecondRun_DoesNotCreateSecondStub()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(_ => SinglePage(
                BookSource(9, "Meditations", "Marcus Aurelius",
                    new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" })));

            // Act
            var first = await _service.SyncHighlightsFromReadwiseAsync();
            var second = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            first.StubBooksCreatedCount.Should().Be(1);
            second.StubBooksCreatedCount.Should().Be(0);
            second.UpdatedCount.Should().Be(1);
            (await Context.Books.CountAsync()).Should().Be(1);
        }

        [Fact]
        public async Task SyncHighlights_SameSourceOnTwoPages_CreatesOneStub()
        {
            // Arrange — Readwise can split one source's highlights across export pages
            _service.ExportPageDelayMs = 0;
            var page1 = new ReadwiseExportResponse
            {
                nextPageCursor = "page-2",
                results = new List<ReadwiseExportBookDto>
                {
                    BookSource(9, "Meditations", "Marcus Aurelius",
                        new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" })
                }
            };
            var page2 = SinglePage(
                BookSource(9, "Meditations", "Marcus Aurelius",
                    new ReadwiseExportHighlightDto { id = 78, text = "Amor fati" }));
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), null).Returns(page1);
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), "page-2").Returns(page2);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.StubBooksCreatedCount.Should().Be(1);
            result.CreatedCount.Should().Be(2);
            var stub = await Context.Books.SingleAsync();
            (await Context.Highlights.ToListAsync()).Should().OnlyContain(h => h.BookId == stub.Id);
        }

        [Fact]
        public async Task SyncHighlights_DeletedBookSource_DoesNotCreateStub()
        {
            // Arrange — tombstoned source; nothing live to attach a stub to
            _service.ExportPageDelayMs = 0;
            var source = BookSource(9, "Deleted Book", "Someone",
                new ReadwiseExportHighlightDto { id = 77, text = "Gone" });
            source.is_deleted = true;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(source));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.StubBooksCreatedCount.Should().Be(0);
            (await Context.Books.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task SyncHighlights_OnlyDiscardedHighlights_DoesNotCreateStub()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                BookSource(9, "Skimmed Book", "Someone",
                    new ReadwiseExportHighlightDto { id = 77, text = "Hidden", is_discard = true },
                    new ReadwiseExportHighlightDto { id = 78, text = "Removed", is_deleted = true })));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.StubBooksCreatedCount.Should().Be(0);
            result.CreatedCount.Should().Be(0);
            (await Context.Books.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task SyncHighlights_ArticleCategory_NeverCreatesStubBook()
        {
            // Arrange — an unmatched article stays unlinked; stubs are a books-only behavior
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                new ReadwiseExportBookDto
                {
                    user_book_id = 9,
                    title = "Some Blog Post",
                    author = "Blogger",
                    category = "articles",
                    source_url = "https://example.com/post",
                    highlights = new List<ReadwiseExportHighlightDto>
                    {
                        new ReadwiseExportHighlightDto { id = 77, text = "Quote" }
                    }
                }));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.CreatedCount.Should().Be(1);
            result.LinkedCount.Should().Be(0);
            result.StubBooksCreatedCount.Should().Be(0);
            (await Context.Books.CountAsync()).Should().Be(0);
            (await Context.Highlights.SingleAsync()).BookId.Should().BeNull();
        }

        private static ReadwiseExportBookDto ArticleSource(
            int userBookId, string title, string source, string? sourceUrl, params ReadwiseExportHighlightDto[] highlights) =>
            new()
            {
                user_book_id = userBookId,
                title = title,
                author = "Some Writer",
                category = "articles",
                source = source,
                source_url = sourceUrl,
                cover_image_url = "https://images.example.com/cover.png",
                highlights = highlights.ToList()
            };

        [Theory]
        [InlineData("instapaper")]
        [InlineData("medium")]
        public async Task SyncHighlights_UnmatchedInstapaperOrMediumArticle_CreatesCompletedStubArticle(string source)
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                ArticleSource(9, "How to Think Without Googling", source, "https://medium.com/p/308da944139d",
                    new ReadwiseExportHighlightDto { id = 77, text = "One" },
                    new ReadwiseExportHighlightDto { id = 78, text = "Two" })));

            // Act
            var (report, changedIds) = await _service.SyncHighlightsExportAsync(null, null, null);

            // Assert
            report.StubArticlesCreatedCount.Should().Be(1);
            report.StubBooksCreatedCount.Should().Be(0);
            report.LinkedCount.Should().Be(2);

            var stub = await Context.Articles.SingleAsync();
            stub.Title.Should().Be("How to Think Without Googling");
            stub.Author.Should().Be("Some Writer");
            stub.Link.Should().Be("https://medium.com/p/308da944139d");
            stub.Thumbnail.Should().Be("https://images.example.com/cover.png");
            stub.Status.Should().Be(Status.Completed);
            stub.MediaType.Should().Be(MediaType.Article);
            changedIds.Should().Contain(stub.Id);
            (await Context.Highlights.ToListAsync()).Should().OnlyContain(h => h.ArticleId == stub.Id);
        }

        [Fact]
        public async Task SyncHighlights_ReaderNewsletter_CreatesStubWithoutLink_AndReusesItOnTheNextRun()
        {
            // Arrange — a forwarded email has a mailto: source URL
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(_ => SinglePage(
                ArticleSource(9, "Weekly Digest #12", "reader", "mailto:reader-forwarded-email/abc123",
                    new ReadwiseExportHighlightDto { id = 77, text = "Quote" })));

            // Act
            var first = await _service.SyncHighlightsFromReadwiseAsync();
            var second = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            first.StubArticlesCreatedCount.Should().Be(1);
            second.StubArticlesCreatedCount.Should().Be(0);
            var stub = await Context.Articles.SingleAsync();
            stub.Link.Should().BeNull();
            (await Context.Highlights.SingleAsync()).ArticleId.Should().Be(stub.Id);
        }

        [Theory]
        [InlineData("reader", "https://www.youtube.com/watch?v=riO3e-FBieA")]
        [InlineData("highly", "https://jamesclear.com/3-stages-of-failure")]
        public async Task SyncHighlights_UnmatchedReaderWebOrHighlyArticle_StaysUnlinked(string source, string url)
        {
            // Arrange — these wait until the article itself is saved
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                ArticleSource(9, "Some Page", source, url,
                    new ReadwiseExportHighlightDto { id = 77, text = "Quote" })));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.StubArticlesCreatedCount.Should().Be(0);
            (await Context.Articles.CountAsync()).Should().Be(0);
            (await Context.Highlights.SingleAsync()).ArticleId.Should().BeNull();
        }

        [Fact]
        public async Task SyncHighlights_Supplemental_LinksToLibraryBook_WithoutTakingItsReadwiseId()
        {
            // Arrange — Readwise's short title vs the Goodreads title with a subtitle
            _service.ExportPageDelayMs = 0;
            var book = new Book { Id = Guid.NewGuid(), Title = "The Woman Warrior: Memoirs of a Girlhood Among Ghosts", Author = "Maxine Hong Kingston" };
            Context.Books.Add(book);
            await Context.SaveChangesAsync();
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                new ReadwiseExportBookDto
                {
                    user_book_id = 555,
                    title = "The Woman Warrior",
                    author = "Maxine Hong Kingston",
                    category = "supplementals",
                    source = "supplemental",
                    highlights = new List<ReadwiseExportHighlightDto> { new() { id = 77, text = "Popular quote" } }
                }));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.LinkedCount.Should().Be(1);
            result.StubBooksCreatedCount.Should().Be(0);
            (await Context.Highlights.SingleAsync()).BookId.Should().Be(book.Id);
            (await Context.Books.SingleAsync()).ReadwiseBookId.Should().BeNull();
        }

        [Fact]
        public async Task SyncHighlights_UpdateBranch_LinksExistingOrphanToBook()
        {
            // Arrange — the highlight was synced before the book existed locally
            _service.ExportPageDelayMs = 0;
            var book = new Book { Id = Guid.NewGuid(), Title = "Meditations", Author = "Marcus Aurelius" };
            Context.Books.Add(book);
            Context.Highlights.Add(new Highlight
            {
                Id = Guid.NewGuid(),
                ReadwiseId = 77,
                Text = "Memento mori",
                Title = "Meditations",
                Author = "Marcus Aurelius",
                Category = "books"
            });
            await Context.SaveChangesAsync();

            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                BookSource(9, "Meditations", "Marcus Aurelius",
                    new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" })));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.UpdatedCount.Should().Be(1);
            result.CreatedCount.Should().Be(0);
            result.LinkedCount.Should().Be(1);
            var linked = await Context.Highlights.SingleAsync(h => h.ReadwiseId == 77);
            linked.BookId.Should().Be(book.Id);
            linked.ReadwiseBookId.Should().Be(9);
        }

        [Fact]
        public async Task SyncHighlights_UpdateBranch_OrphanWithNoBook_GetsStub()
        {
            // Arrange — a full re-sync is the backfill for pre-existing orphans
            _service.ExportPageDelayMs = 0;
            Context.Highlights.Add(new Highlight
            {
                Id = Guid.NewGuid(),
                ReadwiseId = 77,
                Text = "Memento mori",
                Title = "Meditations",
                Author = "Marcus Aurelius",
                Category = "books"
            });
            await Context.SaveChangesAsync();

            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                BookSource(9, "Meditations", "Marcus Aurelius",
                    new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" })));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.StubBooksCreatedCount.Should().Be(1);
            result.LinkedCount.Should().Be(1);
            var stub = await Context.Books.SingleAsync();
            (await Context.Highlights.SingleAsync()).BookId.Should().Be(stub.Id);
        }

        [Fact]
        public async Task SyncHighlights_UpdateBranch_DoesNotRelinkAlreadyLinkedHighlight()
        {
            // Arrange — an explicit existing link is never overridden by the matcher
            _service.ExportPageDelayMs = 0;
            var chosen = new Book { Id = Guid.NewGuid(), Title = "Meditations", Author = "Marcus Aurelius" };
            var other = new Book { Id = Guid.NewGuid(), Title = "Other", Author = "Someone", ReadwiseBookId = 9 };
            Context.Books.AddRange(chosen, other);
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), ReadwiseId = 77, Text = "Memento mori", BookId = chosen.Id });
            await Context.SaveChangesAsync();

            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(SinglePage(
                BookSource(9, "Other", "Someone",
                    new ReadwiseExportHighlightDto { id = 77, text = "Memento mori" })));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.LinkedCount.Should().Be(0);
            (await Context.Highlights.SingleAsync()).BookId.Should().Be(chosen.Id);
        }

        [Fact]
        public async Task SyncHighlights_DeletedInReadwise_RemovesExistingRow()
        {
            // Arrange — we already imported ReadwiseId 42; Readwise now reports it deleted
            _service.ExportPageDelayMs = 0;
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), ReadwiseId = 42, Text = "Old copy" });
            await Context.SaveChangesAsync();

            var page = SinglePage(new ReadwiseExportBookDto
            {
                user_book_id = 7,
                title = "Sync Book",
                highlights = new List<ReadwiseExportHighlightDto>
                {
                    new ReadwiseExportHighlightDto { id = 42, text = "Old copy", is_deleted = true }
                }
            });
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(page);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.Success.Should().BeTrue();
            result.DeletedCount.Should().Be(1);
            result.CreatedCount.Should().Be(0);
            result.UpdatedCount.Should().Be(0);
            (await Context.Highlights.AnyAsync(h => h.ReadwiseId == 42)).Should().BeFalse();
            await _mockTypesenseService.Received(1).DeleteHighlightAsync(Arg.Any<Guid>());
        }

        [Fact]
        public async Task SyncHighlights_DiscardedInReadwise_RemovesExistingRow()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), ReadwiseId = 43, Text = "Discarded copy" });
            await Context.SaveChangesAsync();

            var page = SinglePage(new ReadwiseExportBookDto
            {
                user_book_id = 7,
                title = "Sync Book",
                highlights = new List<ReadwiseExportHighlightDto>
                {
                    new ReadwiseExportHighlightDto { id = 43, text = "Discarded copy", is_discard = true }
                }
            });
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(page);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.DeletedCount.Should().Be(1);
            (await Context.Highlights.AnyAsync(h => h.ReadwiseId == 43)).Should().BeFalse();
        }

        [Fact]
        public async Task SyncHighlights_TombstoneForUnknownHighlight_IsIgnoredWithoutCreating()
        {
            // Arrange — deleted in Readwise, never imported here
            _service.ExportPageDelayMs = 0;
            var page = SinglePage(new ReadwiseExportBookDto
            {
                user_book_id = 7,
                title = "Sync Book",
                highlights = new List<ReadwiseExportHighlightDto>
                {
                    new ReadwiseExportHighlightDto { id = 44, text = "Never imported", is_deleted = true }
                }
            });
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(page);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.Success.Should().BeTrue();
            result.CreatedCount.Should().Be(0);
            result.DeletedCount.Should().Be(0);
            (await Context.Highlights.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task SyncHighlights_BookDeletedInReadwise_RemovesItsHighlights()
        {
            // Arrange — the whole source is tombstoned; nested highlights go with it
            _service.ExportPageDelayMs = 0;
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), ReadwiseId = 45, Text = "From deleted book" });
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), ReadwiseId = 46, Text = "Also from deleted book" });
            await Context.SaveChangesAsync();

            var page = SinglePage(new ReadwiseExportBookDto
            {
                user_book_id = 8,
                title = "Deleted Book",
                is_deleted = true,
                highlights = new List<ReadwiseExportHighlightDto>
                {
                    new ReadwiseExportHighlightDto { id = 45, text = "From deleted book" },
                    new ReadwiseExportHighlightDto { id = 46, text = "Also from deleted book" }
                }
            });
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(page);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.DeletedCount.Should().Be(2);
            (await Context.Highlights.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task SyncHighlights_LiveHighlightAlongsideTombstone_IsStillSynced()
        {
            // Arrange — one live, one deleted in the same source
            _service.ExportPageDelayMs = 0;
            var page = SinglePage(new ReadwiseExportBookDto
            {
                user_book_id = 7,
                title = "Sync Book",
                highlights = new List<ReadwiseExportHighlightDto>
                {
                    new ReadwiseExportHighlightDto { id = 47, text = "Still alive" },
                    new ReadwiseExportHighlightDto { id = 48, text = "Gone", is_deleted = true }
                }
            });
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(page);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.CreatedCount.Should().Be(1);
            result.DeletedCount.Should().Be(0);
            (await Context.Highlights.SingleAsync()).ReadwiseId.Should().Be(47);
        }

        [Fact]
        public async Task BulkCreateHighlightsAsync_AutoLinksBookByTitleAndAuthor()
        {
            // Arrange
            var book = new Book { Id = Guid.NewGuid(), Title = "Meditations", Author = "Marcus Aurelius" };
            Context.Books.Add(book);
            await Context.SaveChangesAsync();

            var dtos = new List<CreateHighlightDto>
            {
                new CreateHighlightDto
                {
                    Text = "Memento mori",
                    Title = "Meditations",
                    Author = "Marcus Aurelius",
                    Category = "books"
                }
            };

            // Act
            var result = await _service.BulkCreateHighlightsAsync(dtos);

            // Assert
            result.Created.Should().Be(1);
            result.Linked.Should().Be(1);
            var saved = await Context.Highlights.SingleAsync(h => h.Text == "Memento mori");
            saved.BookId.Should().Be(book.Id);
        }

        [Fact]
        public async Task BulkCreateHighlightsAsync_ExplicitLink_SkipsAutoLinking()
        {
            // Arrange — caller-provided link must be respected, not second-guessed
            var explicitBookId = Guid.NewGuid();
            Context.Books.Add(new Book { Id = explicitBookId, Title = "Chosen Book", Author = "Someone" });
            Context.Articles.Add(TestDataFactory.CreateArticle("Decoy Article"));
            await Context.SaveChangesAsync();

            var dtos = new List<CreateHighlightDto>
            {
                new CreateHighlightDto
                {
                    Text = "Explicitly linked",
                    Title = "Decoy Article",
                    Category = "articles",
                    BookId = explicitBookId
                }
            };

            // Act
            var result = await _service.BulkCreateHighlightsAsync(dtos);

            // Assert
            result.Created.Should().Be(1);
            result.Linked.Should().Be(0);
            var saved = await Context.Highlights.SingleAsync(h => h.Text == "Explicitly linked");
            saved.BookId.Should().Be(explicitBookId);
            saved.ArticleId.Should().BeNull();
        }

        [Fact]
        public async Task BulkCreateHighlightsAsync_ReUpload_UpdatesInPlaceInsteadOfDuplicating()
        {
            // Arrange — the same file uploaded twice, the second time with an edited note
            var dtos = new List<CreateHighlightDto>
            {
                new CreateHighlightDto { Text = "First highlight", Title = "Some Book", Note = "v1" },
                new CreateHighlightDto { Text = "Second highlight", Title = "Some Book" }
            };
            await _service.BulkCreateHighlightsAsync(dtos);

            dtos[0].Note = "v2";

            // Act
            var result = await _service.BulkCreateHighlightsAsync(dtos);

            // Assert — no new rows; the note edit landed
            result.Created.Should().Be(0);
            result.Updated.Should().Be(2);
            (await Context.Highlights.CountAsync()).Should().Be(2);
            (await Context.Highlights.SingleAsync(h => h.Text == "First highlight")).Note.Should().Be("v2");
        }

        [Fact]
        public async Task BulkCreateHighlightsAsync_DuplicateWithinBatch_ImportsFirstAndSkipsRest()
        {
            var dtos = new List<CreateHighlightDto>
            {
                new CreateHighlightDto { Text = "Same text", Title = "Same Book" },
                new CreateHighlightDto { Text = "Same text", Title = "Same Book" },
                new CreateHighlightDto { Text = "Same text", Title = "Same Book" }
            };

            var result = await _service.BulkCreateHighlightsAsync(dtos);

            result.Created.Should().Be(1);
            result.Skipped.Should().Be(2);
            (await Context.Highlights.CountAsync()).Should().Be(1);
        }

        [Fact]
        public async Task BulkCreateHighlightsAsync_MatchesReadwiseRow_PreservesReadwiseIdAndLink()
        {
            // Arrange — the highlight already exists from a Readwise sync, linked to a book
            var book = new Book { Id = Guid.NewGuid(), Title = "Meditations", Author = "Marcus Aurelius" };
            Context.Books.Add(book);
            Context.Highlights.Add(new Highlight
            {
                Id = Guid.NewGuid(),
                ReadwiseId = 555,
                Text = "Memento mori",
                Title = "Meditations",
                BookId = book.Id
            });
            await Context.SaveChangesAsync();

            var dtos = new List<CreateHighlightDto>
            {
                new CreateHighlightDto { Text = "Memento mori", Title = "MEDITATIONS", Note = "from markdown" }
            };

            // Act — title matching is case-insensitive
            var result = await _service.BulkCreateHighlightsAsync(dtos);

            // Assert — one row, still Readwise-owned, still linked, note added
            result.Created.Should().Be(0);
            result.Updated.Should().Be(1);
            var saved = await Context.Highlights.SingleAsync();
            saved.ReadwiseId.Should().Be(555);
            saved.BookId.Should().Be(book.Id);
            saved.Note.Should().Be("from markdown");
        }

        [Fact]
        public async Task BulkCreateHighlightsAsync_SameTitleDifferentText_CreatesNewRow()
        {
            Context.Highlights.Add(new Highlight { Id = Guid.NewGuid(), Text = "Old text", Title = "Some Book" });
            await Context.SaveChangesAsync();

            var result = await _service.BulkCreateHighlightsAsync(new List<CreateHighlightDto>
            {
                new CreateHighlightDto { Text = "New text", Title = "Some Book" }
            });

            result.Created.Should().Be(1);
            result.Updated.Should().Be(0);
            (await Context.Highlights.CountAsync()).Should().Be(2);
        }

        [Fact]
        public async Task SyncHighlightsFromReadwiseAsync_PageCapReached_SurfacesWarning()
        {
            // Arrange — every page reports another page after it, so the sync
            // must stop at the safety limit and say so
            _service.ExportPageDelayMs = 0;
            var neverEndingPage = new ReadwiseExportResponse
            {
                nextPageCursor = "more",
                results = new List<ReadwiseExportBookDto>
                {
                    new ReadwiseExportBookDto
                    {
                        title = "Book",
                        highlights = new List<ReadwiseExportHighlightDto>()
                    }
                }
            };
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(neverEndingPage);

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert
            result.Success.Should().BeTrue();
            result.WarningMessage.Should().NotBeNull();
            result.WarningMessage.Should().Contain("safety limit");
            await _mockReadwiseClient.Received(100).GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>());
        }

        [Fact]
        public async Task SyncHighlightsExportAsync_DeadlinePassed_StopsAfterAPage_AndReturnsTheNextCursor()
        {
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(new ReadwiseExportResponse
                {
                    nextPageCursor = "page-2",
                    results = new List<ReadwiseExportBookDto>
                    {
                        new ReadwiseExportBookDto { title = "Book", highlights = new List<ReadwiseExportHighlightDto>() }
                    }
                });

            var result = (await _service.SyncHighlightsExportAsync(null, null, deadline: DateTime.UtcNow.AddSeconds(-1))).Report;

            result.Success.Should().BeTrue();
            result.MorePending.Should().BeTrue();
            result.PagesProcessed.Should().Be(1);
            result.NextPageCursor.Should().Be("page-2");
            result.WarningMessage.Should().Contain("time budget");
            await _mockReadwiseClient.Received(1).GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>());
        }

        [Fact]
        public async Task SyncHighlightsExportAsync_SavedCursorRejected_RestartsFromTheFirstPage()
        {
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), "stale")
                .Returns<ReadwiseExportResponse>(_ => throw new HttpRequestException("bad cursor", null, System.Net.HttpStatusCode.BadRequest));
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Is<string?>(c => c == null))
                .Returns(new ReadwiseExportResponse { results = new List<ReadwiseExportBookDto>() });

            var result = (await _service.SyncHighlightsExportAsync(null, "stale", deadline: null)).Report;

            result.Success.Should().BeTrue();
            result.Resumed.Should().BeTrue();
            result.MorePending.Should().BeFalse();
            result.NextPageCursor.Should().BeNull();
            await _mockReadwiseClient.Received(1).GetExportAsync(Arg.Any<string?>(), Arg.Is<string?>(c => c == null));
        }

        #region Tags → Topics (retro pass)

        private ReadwiseExportResponse SinglePageExport(params ReadwiseExportHighlightDto[] highlights) =>
            new ReadwiseExportResponse
            {
                nextPageCursor = null,
                results = new List<ReadwiseExportBookDto>
                {
                    new ReadwiseExportBookDto
                    {
                        user_book_id = 7,
                        title = "Topic Book",
                        author = "Topic Author",
                        category = "books",
                        highlights = highlights.ToList()
                    }
                }
            };

        [Fact]
        public async Task SyncHighlights_NewHighlightWithTags_DerivesNormalizedTopics()
        {
            // Arrange — tags arrive untrimmed and mixed-case
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(SinglePageExport(new ReadwiseExportHighlightDto
                {
                    id = 42,
                    text = "Text",
                    tags = new List<ReadwiseExportTagDto>
                    {
                        new ReadwiseExportTagDto { name = " Philosophy " },
                        new ReadwiseExportTagDto { name = "STOICISM" }
                    }
                }));

            // Act
            await _service.SyncHighlightsFromReadwiseAsync();

            // Assert — tags string normalized, topic links mirror it
            var saved = await Context.Highlights.Include(h => h.Topics).SingleAsync(h => h.ReadwiseId == 42);
            saved.Tags.Should().Be("philosophy,stoicism");
            saved.Topics.Select(t => t.Name).Should().BeEquivalentTo(new[] { "philosophy", "stoicism" });
        }

        [Fact]
        public async Task SyncHighlights_ExistingHighlight_TopicsReplacedToMatchTags()
        {
            // Arrange — Readwise is source of truth for tags: a removed tag drops its topic link
            var oldTopic = new Topic { Name = "oldtag" };
            var highlight = new Highlight { Id = Guid.NewGuid(), ReadwiseId = 42, Text = "Text", Tags = "oldtag" };
            highlight.Topics.Add(oldTopic);
            Context.Highlights.Add(highlight);
            await Context.SaveChangesAsync();

            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(SinglePageExport(new ReadwiseExportHighlightDto
                {
                    id = 42,
                    text = "Text",
                    tags = new List<ReadwiseExportTagDto> { new ReadwiseExportTagDto { name = "newtag" } }
                }));

            // Act
            await _service.SyncHighlightsFromReadwiseAsync();

            // Assert — link replaced; the Topic entity itself survives
            var saved = await Context.Highlights.Include(h => h.Topics).SingleAsync(h => h.ReadwiseId == 42);
            saved.Tags.Should().Be("newtag");
            saved.Topics.Select(t => t.Name).Should().BeEquivalentTo(new[] { "newtag" });
            Context.Topics.Any(t => t.Name == "oldtag").Should().BeTrue();
        }

        [Fact]
        public async Task SyncHighlights_SharedNewTag_CreatesOneTopicAndReusesExisting()
        {
            // Arrange — one pre-existing topic, one brand-new tag shared by two highlights
            Context.Topics.Add(new Topic { Name = "philosophy" });
            await Context.SaveChangesAsync();

            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(SinglePageExport(
                    new ReadwiseExportHighlightDto
                    {
                        id = 1,
                        text = "First",
                        tags = new List<ReadwiseExportTagDto>
                        {
                            new ReadwiseExportTagDto { name = "philosophy" },
                            new ReadwiseExportTagDto { name = "brand-new" }
                        }
                    },
                    new ReadwiseExportHighlightDto
                    {
                        id = 2,
                        text = "Second",
                        tags = new List<ReadwiseExportTagDto> { new ReadwiseExportTagDto { name = "brand-new" } }
                    }));

            // Act
            await _service.SyncHighlightsFromReadwiseAsync();

            // Assert — no duplicate Topic rows for either name
            Context.Topics.Count(t => t.Name == "philosophy").Should().Be(1);
            Context.Topics.Count(t => t.Name == "brand-new").Should().Be(1);
        }

        [Fact]
        public async Task SyncHighlights_MalformedHighlightedAt_StoresNullInsteadOfAborting()
        {
            // Arrange
            _service.ExportPageDelayMs = 0;
            _mockReadwiseClient.GetExportAsync(Arg.Any<string?>(), Arg.Any<string?>())
                .Returns(SinglePageExport(new ReadwiseExportHighlightDto
                {
                    id = 42,
                    text = "Text",
                    highlighted_at = "not-a-date"
                }));

            // Act
            var result = await _service.SyncHighlightsFromReadwiseAsync();

            // Assert — the highlight imports; only the date is dropped
            result.Success.Should().BeTrue();
            result.CreatedCount.Should().Be(1);
            var saved = await Context.Highlights.SingleAsync(h => h.ReadwiseId == 42);
            saved.HighlightedAt.Should().BeNull();
        }

        [Fact]
        public async Task CreateHighlightAsync_Tags_NormalizedAndTopicsDerived()
        {
            // Act
            var result = await _service.CreateHighlightAsync(new CreateHighlightDto
            {
                Text = "Text",
                Tags = new List<string> { " Philosophy ", "STOICISM", "philosophy" }
            });

            // Assert
            result.Tags.Should().Be("philosophy,stoicism");
            var saved = await Context.Highlights.Include(h => h.Topics).SingleAsync(h => h.Id == result.Id);
            saved.Topics.Select(t => t.Name).Should().BeEquivalentTo(new[] { "philosophy", "stoicism" });
        }

        [Fact]
        public async Task UpdateHighlightAsync_Tags_ReconcileTopicLinks()
        {
            // Arrange
            var highlightId = Guid.NewGuid();
            var highlight = new Highlight { Id = highlightId, Text = "Text", Tags = "oldtag" };
            highlight.Topics.Add(new Topic { Name = "oldtag" });
            Context.Highlights.Add(highlight);
            await Context.SaveChangesAsync();

            // Act
            await _service.UpdateHighlightAsync(highlightId, new UpdateHighlightDto
            {
                Tags = new List<string> { "newtag" }
            });

            // Assert
            var saved = await Context.Highlights.Include(h => h.Topics).SingleAsync(h => h.Id == highlightId);
            saved.Tags.Should().Be("newtag");
            saved.Topics.Select(t => t.Name).Should().BeEquivalentTo(new[] { "newtag" });
        }

        [Fact]
        public async Task BulkCreateHighlightsAsync_SetsContractFields_AndDerivesTopics()
        {
            // Act
            var result = await _service.BulkCreateHighlightsAsync(new List<CreateHighlightDto>
            {
                new CreateHighlightDto { Text = "One", Title = "Bulk Source", Tags = new List<string> { " Shared " } },
                new CreateHighlightDto { Text = "Two", Title = "Bulk Source", Tags = new List<string> { "shared" } }
            });

            // Assert — contract fields plus topic derivation across the batch
            result.Success.Should().BeTrue();
            result.Operation.Should().Be("highlight-bulk-import");
            result.Created.Should().Be(2);
            result.CompletedAt.Should().NotBeNull();
            result.Duration.Should().NotBeNull();
            result.TotalProcessed.Should().Be(2);
            Context.Topics.Count(t => t.Name == "shared").Should().Be(1);
            var saved = await Context.Highlights.Include(h => h.Topics).ToListAsync();
            saved.Should().OnlyContain(h => h.Topics.Any(t => t.Name == "shared"));
        }

        [Fact]
        public async Task BackfillHighlightTopicsAsync_NormalizesLegacyTagsAndDerivesTopics_Idempotently()
        {
            // Arrange — legacy rows written before trimming was consistent
            Context.Highlights.AddRange(
                new Highlight { Id = Guid.NewGuid(), Text = "A", Tags = " Philosophy ,stoicism" },
                new Highlight { Id = Guid.NewGuid(), Text = "B", Tags = "philosophy" },
                new Highlight { Id = Guid.NewGuid(), Text = "C", Tags = null });
            await Context.SaveChangesAsync();

            // Act
            var firstRun = await _service.BackfillHighlightTopicsAsync();
            var secondRun = await _service.BackfillHighlightTopicsAsync();

            // Assert
            firstRun.Should().Be(2);
            secondRun.Should().Be(0);
            Context.Topics.Count(t => t.Name == "philosophy").Should().Be(1);
            var tagged = await Context.Highlights.Include(h => h.Topics).Where(h => h.Tags != null).ToListAsync();
            tagged.Single(h => h.Text == "A").Tags.Should().Be("philosophy,stoicism");
            tagged.Single(h => h.Text == "A").Topics.Should().HaveCount(2);
            tagged.Single(h => h.Text == "B").Topics.Should().HaveCount(1);
        }

        #endregion
    }
}
