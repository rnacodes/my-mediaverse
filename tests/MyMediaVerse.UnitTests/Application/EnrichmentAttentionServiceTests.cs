using AwesomeAssertions;
using MyMediaVerse.Application.Services;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.UnitTests.TestData;
using MyMediaVerse.UnitTests.TestHelpers;

namespace MyMediaVerse.UnitTests.Application
{
    [Trait("Category", "Unit")]
    public class EnrichmentAttentionServiceTests : InMemoryDbTestBase
    {
        private readonly EnrichmentAttentionService _service;

        public EnrichmentAttentionServiceTests()
        {
            _service = new EnrichmentAttentionService(Context);
        }

        private static Note NewNote(string title) => new()
        {
            Slug = title.ToLowerInvariant().Replace(' ', '-'),
            Title = title,
            VaultName = "test-vault"
        };

        private async Task SeedMixedLibraryAsync()
        {
            var notFound = TestDataFactory.CreateBook("Missing Book", "A");
            notFound.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound, "No match on Google Books", new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc));

            var enriched = TestDataFactory.CreateBook("Fine Book", "B");
            enriched.RecordEnrichmentAttempt(EnrichmentOutcome.Enriched);

            var untouched = TestDataFactory.CreateBook("Never Tried", "C");

            var failedSite = TestDataFactory.CreateWebsite("Down Site", "https://down.example.com");
            failedSite.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, "The page could not be fetched (status 503)", new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc));

            var skippedByHand = TestDataFactory.CreateNewPodcastSeries("Spotify Only Show");
            skippedByHand.SkipEnrichment = true;

            var failedNote = NewNote("Broken Note");
            failedNote.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, "The description service did not answer", new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc));

            var emptyNote = NewNote("Empty Note");
            emptyNote.RecordEnrichmentAttempt(EnrichmentOutcome.Skipped, "The note has no text");

            Context.AddRange(notFound, enriched, untouched, failedSite, skippedByHand, failedNote, emptyNote);
            await Context.SaveChangesAsync();
        }

        [Fact]
        public async Task GetAttentionListAsync_ListsProblemsAndSkippedItems_MostRecentAttemptFirst()
        {
            await SeedMixedLibraryAsync();

            var result = await _service.GetAttentionListAsync(null, null, 1, 50);

            result.TotalCount.Should().Be(4);
            result.Items.Select(i => i.Title).Should().Equal("Down Site", "Broken Note", "Missing Book", "Spotify Only Show");
            result.Items.Single(i => i.Title == "Broken Note").Type.Should().Be("Note");
            result.Items.Single(i => i.Title == "Broken Note").Slug.Should().Be("broken-note");
            result.Items.Single(i => i.Title == "Spotify Only Show").Reason.Should().Be(EnrichmentAttentionService.SkippedByHandReason);
        }

        [Fact]
        public async Task GetAttentionListAsync_FiltersByTypeAndReason_AndKeepsTheFullFilterLists()
        {
            await SeedMixedLibraryAsync();

            var byType = await _service.GetAttentionListAsync("note", null, 1, 50);
            byType.Items.Select(i => i.Title).Should().Equal("Broken Note");

            var byReason = await _service.GetAttentionListAsync(null, "No match on Google Books", 1, 50);
            byReason.Items.Select(i => i.Title).Should().Equal("Missing Book");

            byReason.Types.Select(t => t.Value).Should().BeEquivalentTo("Book", "Website", "Podcast", "Note");
            byReason.Reasons.Should().HaveCount(4);
        }

        [Fact]
        public async Task GetAttentionListAsync_PagesTheList_AndCapsThePageSize()
        {
            await SeedMixedLibraryAsync();

            var second = await _service.GetAttentionListAsync(null, null, 2, 3);
            second.TotalCount.Should().Be(4);
            second.Items.Select(i => i.Title).Should().Equal("Spotify Only Show");

            var capped = await _service.GetAttentionListAsync(null, null, 1, 5000);
            capped.PageSize.Should().Be(EnrichmentAttentionService.MaxPageSize);
        }

        [Fact]
        public async Task SetSkipAsync_SetsAndClearsTheFlag_OnAMediaItemAndOnANote()
        {
            var book = TestDataFactory.CreateBook("Missing Book", "A");
            book.EnrichmentNotFoundCount = 2;
            var note = NewNote("Broken Note");
            Context.AddRange(book, note);
            await Context.SaveChangesAsync();

            (await _service.SetSkipAsync(book.Id, true))!.SkipEnrichment.Should().BeTrue();
            (await _service.SetSkipAsync(note.Id, true))!.Type.Should().Be("Note");

            var cleared = await _service.SetSkipAsync(book.Id, false);
            cleared!.SkipEnrichment.Should().BeFalse();
            cleared.NotFoundCount.Should().Be(0);

            Context.ChangeTracker.Clear();
            (await Context.Notes.FindAsync(note.Id))!.SkipEnrichment.Should().BeTrue();
            (await Context.Books.FindAsync(book.Id))!.SkipEnrichment.Should().BeFalse();
        }

        [Fact]
        public async Task GetAttentionListAsync_IncludesItemsWaitingForReview()
        {
            var stub = TestDataFactory.CreateBook("Clippings Stub", "Someone");
            stub.MarkNeedsReview("Created from a Kindle clippings upload that matched no book or article");
            Context.Add(stub);
            await Context.SaveChangesAsync();

            var result = await _service.GetAttentionListAsync(null, null, 1, 50);

            var item = result.Items.Single();
            item.Outcome.Should().Be(EnrichmentOutcome.NeedsReview);
            item.Reason.Should().Be("Created from a Kindle clippings upload that matched no book or article");
            item.LastAttemptAt.Should().NotBeNull();
        }

        [Fact]
        public async Task MarkReviewedAsync_ClearsTheMark_AndTheItemLeavesTheList()
        {
            var stub = TestDataFactory.CreateBook("Clippings Stub", "Someone");
            stub.MarkNeedsReview("Created from a Kindle clippings upload that matched no book or article");
            Context.Add(stub);
            await Context.SaveChangesAsync();

            var item = await _service.MarkReviewedAsync(stub.Id);

            item!.Outcome.Should().BeNull();
            item.Reason.Should().BeNull();
            item.LastAttemptAt.Should().BeNull();
            (await _service.GetAttentionListAsync(null, null, 1, 50)).TotalCount.Should().Be(0);
        }

        [Fact]
        public async Task MarkReviewedAsync_OnAnItemNotWaitingForReview_ChangesNothing()
        {
            var book = TestDataFactory.CreateBook("Missing Book", "A");
            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound, "No match on Google Books");
            Context.Add(book);
            await Context.SaveChangesAsync();

            var item = await _service.MarkReviewedAsync(book.Id);

            item!.Outcome.Should().Be(EnrichmentOutcome.NotFound);
            item.Reason.Should().Be("No match on Google Books");
            item.NotFoundCount.Should().Be(1);
        }

        [Fact]
        public async Task MarkReviewedAsync_UnknownId_ReturnsNull()
        {
            (await _service.MarkReviewedAsync(Guid.NewGuid())).Should().BeNull();
        }

        [Fact]
        public async Task SetSkipAsync_UnknownId_ReturnsNull()
        {
            (await _service.SetSkipAsync(Guid.NewGuid(), true)).Should().BeNull();
        }
    }
}
