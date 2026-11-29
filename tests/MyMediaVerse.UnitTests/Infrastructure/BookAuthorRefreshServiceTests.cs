using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Infrastructure.Services.Enrichment;
using MyMediaVerse.Shared.DTOs.GoogleBooks;
using MyMediaVerse.Shared.Interfaces;
using MyMediaVerse.UnitTests.TestData;
using MyMediaVerse.UnitTests.TestHelpers;

namespace MyMediaVerse.UnitTests.Infrastructure
{
    /// <summary>
    /// The Google Books and Open Library clients are substituted; no real HTTP.
    /// Covers the changedSince window that lets a nightly run check only new books.
    /// </summary>
    [Trait("Category", "Unit")]
    public class BookAuthorRefreshServiceTests : InMemoryDbTestBase
    {
        private readonly IGoogleBooksApiClient _googleBooks = Substitute.For<IGoogleBooksApiClient>();
        private readonly BookAuthorRefreshService _service;

        public BookAuthorRefreshServiceTests()
        {
            _service = new BookAuthorRefreshService(
                Context,
                _googleBooks,
                Substitute.For<IOpenLibraryApiClient>(),
                Substitute.For<ILogger<BookAuthorRefreshService>>());

            _googleBooks.GetVolumeByIdAsync(Arg.Any<string>()).Returns(new GoogleBooksVolumeDto
            {
                Id = "vol",
                VolumeInfo = new GoogleBooksVolumeInfoDto { Title = "Book", Authors = new[] { "Ann Writer", "Bo Coauthor" } }
            });
        }

        private async Task<Book> SeedBook(string volumeId, DateTime dateAdded, DateTime? enrichedAt = null)
        {
            var book = TestDataFactory.CreateBook("Book " + volumeId, "Ann Writer");
            book.GoogleVolumeId = volumeId;
            book.DateAdded = dateAdded;
            book.EnrichedAt = enrichedAt;
            Context.Books.Add(book);
            await Context.SaveChangesAsync();
            return book;
        }

        [Fact]
        public async Task RefreshAuthorsAsync_WithChangedSince_ChecksOnlyBooksAddedOrMatchedSinceThen()
        {
            var now = DateTime.UtcNow;
            await SeedBook("old", now.AddDays(-30));
            var added = await SeedBook("added", now.AddHours(-2));
            var matched = await SeedBook("matched", now.AddDays(-30), enrichedAt: now.AddHours(-1));

            var (result, updatedIds) = await _service.RefreshAuthorsAsync(0, 100, now.AddDays(-3));

            result.TotalChecked.Should().Be(2);
            updatedIds.Should().BeEquivalentTo(new[] { added.Id, matched.Id });
            await _googleBooks.DidNotReceive().GetVolumeByIdAsync("old");
        }

        [Fact]
        public async Task RefreshAuthorsAsync_WithoutChangedSince_ChecksEveryBook()
        {
            var now = DateTime.UtcNow;
            await SeedBook("old", now.AddDays(-30));
            await SeedBook("added", now.AddHours(-2));

            var (result, _) = await _service.RefreshAuthorsAsync(0, 100);

            result.TotalChecked.Should().Be(2);
            result.UpdatedCount.Should().Be(2);
        }
    }
}
