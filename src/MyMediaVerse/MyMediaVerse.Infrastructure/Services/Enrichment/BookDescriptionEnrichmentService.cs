using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyMediaVerse.Application.Interfaces;
using MyMediaVerse.Application.Utilities;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Shared.DTOs.GoogleBooks;
using MyMediaVerse.Shared.Exceptions;
using MyMediaVerse.Shared.Interfaces;

namespace MyMediaVerse.Infrastructure.Services.Enrichment
{
    /// <summary>
    /// Enriches books from the Google Books API. Looks a book up by ISBN when it has one, otherwise
    /// by title plus author. The title is sent without its series suffix, and a volume is accepted
    /// only when its author is the book's author: written the same way, or written differently
    /// ("Robb, J. D." / "J.D. Robb") with the same title. Every write is fill-only: existing
    /// values are never overwritten, and the external ids the lookup returns are stored so the
    /// book acquires a stable identity for future dedup.
    /// Processes books in batches with rate limiting to respect API guidelines.
    /// </summary>
    public class BookDescriptionEnrichmentService : IBookDescriptionEnrichmentService
    {
        // Placeholder author written by stub creation and imports when the source has no author.
        // A title-only Google lookup has no author guard, so these books are not candidates.
        private const string UnknownAuthor = "Unknown Author";

        private const int TitleAuthorSearchResults = 5;

        /// <summary>
        /// The single definition of "needs enrichment", shared by the count and the batch query:
        /// no description, and either an ISBN or a title plus a real author to look up.
        /// </summary>
        private static readonly Expression<Func<Book, bool>> NeedsEnrichment = b =>
            (b.Description == null || b.Description == "")
            && ((b.ISBN != null && b.ISBN != "")
                || (b.Title != "" && b.Author != "" && b.Author != UnknownAuthor));

        /// <summary>
        /// Days a book Google Books had no description for waits before it is looked up again.
        /// </summary>
        public const int RetryAfterDays = 7;

        /// <summary>
        /// Needs enrichment, is not marked to skip or waiting for review, and either never looked up, or last looked up
        /// long enough ago to be worth another try. Without the retry window, books Google has no
        /// description for would be retried first on every run and stall the queue. A lookup that
        /// ended in an error got no answer, so it does not wait.
        /// </summary>
        private static IQueryable<Book> Eligible(IQueryable<Book> books, DateTime now)
        {
            var retryCutoff = now.AddDays(-RetryAfterDays);
            return books.Where(NeedsEnrichment)
                .Where(b => !b.SkipEnrichment)
                .Where(b => b.EnrichmentOutcome != EnrichmentOutcome.NeedsReview)
                .Where(b => b.LastEnrichmentAttemptAt == null
                    || b.EnrichmentOutcome == EnrichmentOutcome.Failed
                    || b.LastEnrichmentAttemptAt < retryCutoff);
        }

        internal const string NotFoundReason = "No match in Google Books";
        internal const string NoDescriptionReason = "Google Books has this book but no description";
        internal const string NoLookupKeyReason = "No ISBN, or title and author, to look up";

        private readonly IApplicationDbContext _context;
        private readonly IGoogleBooksApiClient _googleBooksClient;
        private readonly ILogger<BookDescriptionEnrichmentService> _logger;

        /// <summary>
        /// Volume ids given to books earlier in the current batch. A batch saves once at the end, so
        /// the database check alone can't see them; two books matching one volume would both take
        /// it and the save would break the unique index.
        /// </summary>
        private readonly HashSet<string> _volumeIdsClaimedThisBatch = new(StringComparer.Ordinal);

        public BookDescriptionEnrichmentService(
            IApplicationDbContext context,
            IGoogleBooksApiClient googleBooksClient,
            ILogger<BookDescriptionEnrichmentService> logger)
        {
            _context = context;
            _googleBooksClient = googleBooksClient;
            _logger = logger;
        }

        /// <inheritdoc />
        public async Task<int> GetBooksNeedingEnrichmentCountAsync()
        {
            return await Eligible(_context.Books, DateTime.UtcNow).CountAsync();
        }

        /// <inheritdoc />
        public async Task<ChangedItemsResult<BookDescriptionEnrichmentResult>> EnrichBooksWithoutDescriptionsAsync(
            int batchSize = 50,
            int delayBetweenCallsMs = 1000,
            CancellationToken cancellationToken = default)
        {
            var enrichedIds = new List<Guid>();
            var report = await EnrichBatchAsync(batchSize, delayBetweenCallsMs, enrichedIds, cancellationToken);
            return new ChangedItemsResult<BookDescriptionEnrichmentResult>(report, enrichedIds);
        }

        private async Task<BookDescriptionEnrichmentResult> EnrichBatchAsync(
            int batchSize,
            int delayBetweenCallsMs,
            List<Guid> enrichedIds,
            CancellationToken cancellationToken)
        {
            var result = new BookDescriptionEnrichmentResult { StartedAt = DateTime.UtcNow };
            _volumeIdsClaimedThisBatch.Clear();

            try
            {
                // Never-looked-up books first, then the longest-waiting retries, oldest added first.
                var booksToEnrich = await Eligible(_context.Books, result.StartedAt)
                    .OrderBy(b => b.LastEnrichmentAttemptAt != null && b.EnrichmentOutcome != EnrichmentOutcome.Failed)
                    .ThenBy(b => b.LastEnrichmentAttemptAt)
                    .ThenBy(b => b.DateAdded)
                    .Take(batchSize)
                    .ToListAsync(cancellationToken);

                result.TotalProcessed = booksToEnrich.Count;

                if (booksToEnrich.Count == 0)
                {
                    _logger.LogInformation("No books found needing description enrichment");
                    result.CompletedAt = DateTime.UtcNow;
                    return result;
                }

                _logger.LogInformation("Starting book description enrichment for {Count} books", booksToEnrich.Count);

                var handled = 0;
                foreach (var book in booksToEnrich)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        _logger.LogInformation("Book description enrichment canceled");
                        result.WasCancelled = true;
                        break;
                    }

                    try
                    {
                        var outcome = await TryEnrichAsync(book, cancellationToken);
                        RecordOutcome(book, outcome.Status);

                        switch (outcome.Status)
                        {
                            case EnrichStatus.Enriched:
                                result.EnrichedCount++;
                                enrichedIds.Add(book.Id);
                                _logger.LogDebug("Enriched {Title}: filled {Fields}", book.Title, string.Join(", ", outcome.FilledFields));
                                break;
                            case EnrichStatus.FoundNoDescription:
                                // The description stays empty, so the book is retried (after RetryAfterDays) if Google Books gains it later.
                                result.FoundNoDescriptionCount++;
                                if (outcome.FilledFields.Count > 0) enrichedIds.Add(book.Id);
                                _logger.LogDebug("Google Books has no description for: {Title}", book.Title);
                                break;
                            case EnrichStatus.NotFound:
                                result.NotFoundCount++;
                                _logger.LogDebug("No Google Books match for: {Title}", book.Title);
                                break;
                            case EnrichStatus.NoLookupKey:
                                result.SkippedCount++;
                                break;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (GoogleBooksDailyLimitException)
                    {
                        // Every later lookup would fail too. This book is left unstamped and
                        // uncounted so it is first in line once the quota resets.
                        result.DailyLimitReached = true;
                        break;
                    }
                    catch (Exception ex)
                    {
                        result.FailedCount++;
                        result.FailedBookIds.Add(book.Id);
                        book.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, ex.Message);
                        result.Errors.Add($"Failed to enrich '{book.Title}': {ex.Message}");
                        _logger.LogWarning(ex, "Failed to enrich description for book: {Title}", book.Title);
                    }

                    handled++;

                    // Rate limiting: delay between API calls
                    if (delayBetweenCallsMs > 0)
                    {
                        await Task.Delay(delayBetweenCallsMs, cancellationToken);
                    }
                }

                // Save all changes, including ids filled on books that still have no description.
                await _context.SaveChangesAsync(cancellationToken);

                if (result.DailyLimitReached)
                {
                    // Only the books actually looked up count as processed.
                    result.TotalProcessed = handled;
                    result.WarningMessage = $"Google Books daily limit reached after {handled} books; the rest wait for the quota to reset"
                        + (result.FailedCount > 0 ? $" ({result.FailedCount} lookups failed before that)" : "");
                    _logger.LogWarning("Book description enrichment stopped at the Google Books daily limit after {Handled} books", handled);
                }
                else if (result.FailedCount > 0)
                {
                    result.WarningMessage = $"{result.FailedCount} of {result.TotalProcessed} book lookups failed";
                }

                result.CompletedAt = DateTime.UtcNow;

                _logger.LogInformation(
                    "Book description enrichment complete. Enriched: {Enriched}, NoDescription: {NoDescription}, NotFound: {NotFound}, Failed: {Failed}, Skipped: {Skipped}",
                    result.EnrichedCount, result.FoundNoDescriptionCount, result.NotFoundCount, result.FailedCount, result.SkippedCount);
            }
            catch (OperationCanceledException)
            {
                result.WasCancelled = true;
                result.CompletedAt = DateTime.UtcNow;
                _logger.LogInformation("Book description enrichment was canceled");
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.ErrorMessage = $"Enrichment run failed: {ex.Message}";
                _logger.LogError(ex, "Book description enrichment run failed");
            }

            return result;
        }

        /// <inheritdoc />
        public async Task<SingleBookEnrichmentResult> EnrichBookByIdAsync(Guid bookId, CancellationToken cancellationToken = default)
        {
            var result = new SingleBookEnrichmentResult();
            Book? book = null;

            try
            {
                book = await _context.Books.FirstOrDefaultAsync(b => b.Id == bookId, cancellationToken);

                if (book == null)
                {
                    result.NotFound = true;
                    result.ErrorMessage = "Book not found";
                    return result;
                }

                result.BookTitle = book.Title;

                if (!string.IsNullOrWhiteSpace(book.Description))
                {
                    // Asking for a book by hand counts as reviewing it, even when there is nothing to fill.
                    if (book.ClearNeedsReview())
                    {
                        await _context.SaveChangesAsync(cancellationToken);
                    }

                    result.AlreadyHasDescription = true;
                    result.Description = book.Description;
                    result.Success = true;
                    return result;
                }

                var outcome = await TryEnrichAsync(book, cancellationToken);
                result.FilledFields = outcome.FilledFields.ToList();

                // Saves the outcome, plus any ids filled from a volume without a description.
                RecordOutcome(book, outcome.Status);
                await _context.SaveChangesAsync(cancellationToken);

                switch (outcome.Status)
                {
                    case EnrichStatus.NoLookupKey:
                        result.NoLookupKey = true;
                        result.ErrorMessage = "Book has no ISBN or title and author to look up";
                        return result;

                    case EnrichStatus.FoundNoDescription:
                    case EnrichStatus.NotFound:
                        result.ErrorMessage = "No description found in Google Books for this book";
                        _logger.LogInformation("No description found for: {Title}", book.Title);
                        return result;

                    case EnrichStatus.Enriched:
                        result.Success = true;
                        result.Description = book.Description;
                        _logger.LogInformation("Successfully enriched {Title}: filled {Fields}", book.Title, string.Join(", ", outcome.FilledFields));
                        return result;
                }
            }
            catch (GoogleBooksDailyLimitException ex)
            {
                result.ErrorMessage = ex.Message;
                _logger.LogWarning("Could not enrich book {BookId}: Google Books daily limit reached", bookId);
            }
            catch (Exception ex)
            {
                result.ErrorMessage = $"Failed to enrich book: {ex.Message}";
                _logger.LogError(ex, "Failed to enrich description for book ID: {BookId}", bookId);
                await TryRecordFailureAsync(book, ex.Message);
            }

            return result;
        }

        private static void RecordOutcome(Book book, EnrichStatus status)
        {
            switch (status)
            {
                case EnrichStatus.Enriched:
                    book.RecordEnrichmentAttempt(EnrichmentOutcome.Enriched);
                    break;
                case EnrichStatus.FoundNoDescription:
                    book.RecordEnrichmentAttempt(EnrichmentOutcome.FoundIncomplete, NoDescriptionReason);
                    break;
                case EnrichStatus.NotFound:
                    book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound, NotFoundReason);
                    break;
                case EnrichStatus.NoLookupKey:
                    book.RecordEnrichmentAttempt(EnrichmentOutcome.Skipped, NoLookupKeyReason);
                    break;
            }
        }

        /// <summary>Stores a failed single-book lookup. Never throws: the caller is already reporting the error.</summary>
        private async Task TryRecordFailureAsync(Book? book, string reason)
        {
            if (book == null) return;

            try
            {
                book.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, reason);
                await _context.SaveChangesAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not record the failed enrichment attempt for book {BookId}", book.Id);
            }
        }

        private enum EnrichStatus { Enriched, FoundNoDescription, NotFound, NoLookupKey }

        private sealed record EnrichOutcome(EnrichStatus Status, IReadOnlyList<string> FilledFields);

        /// <summary>
        /// Looks the book up (ISBN first, then title plus author) and copies every missing field from
        /// the matched volume onto the entity. Does not save; callers decide when to flush.
        /// </summary>
        private async Task<EnrichOutcome> TryEnrichAsync(Book book, CancellationToken cancellationToken)
        {
            var lookupIsbn = IsbnNormalizer.Normalize(book.ISBN);
            var hasTitleAndAuthor = HasTitleAndRealAuthor(book);

            if (lookupIsbn == null && !hasTitleAndAuthor)
            {
                return new EnrichOutcome(EnrichStatus.NoLookupKey, Array.Empty<string>());
            }

            GoogleBooksVolumeDto? volume = null;

            if (lookupIsbn != null)
            {
                _logger.LogDebug("Looking up {Title} by ISBN {ISBN}", book.Title, lookupIsbn);
                var byIsbn = await _googleBooksClient.SearchBooksByISBNAsync(lookupIsbn);
                volume = byIsbn?.Items?.FirstOrDefault(v => v.VolumeInfo != null);
            }

            if (volume == null && hasTitleAndAuthor)
            {
                // Sent the way a catalog writes them: no "(Series, #1)" suffix, author as "First Last".
                var searchAuthor = BookTextNormalizer.PrimaryAuthor(book.Author) ?? BookAuthors.Primary(book.Author);
                var searchTitle = BookTextNormalizer.TitleWithoutSeries(book.Title);
                volume = await SearchByTitleAndAuthorAsync(book, searchTitle, searchAuthor);

                // Catalogs often list a book under its main title only.
                var mainTitle = BookTextNormalizer.TitleWithoutSubtitle(book.Title);
                if (volume == null && !string.Equals(mainTitle, searchTitle, StringComparison.Ordinal))
                {
                    volume = await SearchByTitleAndAuthorAsync(book, mainTitle, searchAuthor);
                }
            }

            if (volume?.VolumeInfo == null)
            {
                return new EnrichOutcome(EnrichStatus.NotFound, Array.Empty<string>());
            }

            var filled = await FillFromVolumeAsync(book, volume, cancellationToken);

            if (filled.Count > 0)
            {
                book.EnrichedAt = DateTime.UtcNow;
                _context.Update(book);
            }

            var status = filled.Contains("description") ? EnrichStatus.Enriched : EnrichStatus.FoundNoDescription;
            return new EnrichOutcome(status, filled);
        }

        private async Task<GoogleBooksVolumeDto?> SearchByTitleAndAuthorAsync(Book book, string title, string author)
        {
            _logger.LogDebug("Looking up {Title} by title and author {Author}", title, author);
            var found = await _googleBooksClient.SearchBooksAsync(
                $"intitle:{title} inauthor:{author}", maxResults: TitleAuthorSearchResults);
            var items = found?.Items;
            if (items == null) return null;

            // The author written the same way wins; otherwise the same author written another
            // way, which also has to carry the same title.
            return items.FirstOrDefault(v => AuthorMatches(v, book.Author))
                ?? items.FirstOrDefault(v => NormalizedMatch(v, book));
        }

        /// <summary>
        /// Fill-only copy of the volume's data onto the book. Returns the names of the fields written.
        /// </summary>
        private async Task<List<string>> FillFromVolumeAsync(Book book, GoogleBooksVolumeDto volume, CancellationToken cancellationToken)
        {
            var info = volume.VolumeInfo!;
            var filled = new List<string>();

            var description = HtmlText.Strip(info.Description);
            if (string.IsNullOrWhiteSpace(book.Description) && description != null)
            {
                book.Description = description;
                filled.Add("description");
            }

            if (string.IsNullOrWhiteSpace(book.ISBN))
            {
                var isbn = IsbnNormalizer.Normalize(info.GetBestIsbn());
                if (isbn != null)
                {
                    book.ISBN = isbn;
                    filled.Add("isbn");
                }
            }

            if (string.IsNullOrWhiteSpace(book.GoogleVolumeId) && !string.IsNullOrWhiteSpace(volume.Id))
            {
                // GoogleVolumeId is unique per book; if another row already carries this id the two
                // are probably duplicates, which is a merge decision for a person, not this job.
                var takenBy = _volumeIdsClaimedThisBatch.Contains(volume.Id)
                    ? "another book in this batch"
                    : await _context.Books
                        .Where(b => b.GoogleVolumeId == volume.Id && b.Id != book.Id)
                        .Select(b => b.Title)
                        .FirstOrDefaultAsync(cancellationToken);

                if (takenBy == null)
                {
                    book.GoogleVolumeId = volume.Id;
                    _volumeIdsClaimedThisBatch.Add(volume.Id);
                    filled.Add("googleVolumeId");
                }
                else
                {
                    _logger.LogWarning(
                        "Not storing Google volume id {VolumeId} on '{Title}': already held by '{OtherTitle}' (possible duplicate)",
                        volume.Id, book.Title, takenBy);
                }
            }

            if (string.IsNullOrWhiteSpace(book.Publisher) && !string.IsNullOrWhiteSpace(info.Publisher))
            {
                book.Publisher = info.Publisher;
                filled.Add("publisher");
            }

            if (book.YearPublished == null)
            {
                var year = info.GetPublishedYear();
                if (year != null)
                {
                    book.YearPublished = year;
                    filled.Add("yearPublished");
                }
            }

            if (string.IsNullOrWhiteSpace(book.Thumbnail))
            {
                var thumbnail = info.ImageLinks?.GetBestThumbnail();
                if (!string.IsNullOrWhiteSpace(thumbnail))
                {
                    book.Thumbnail = thumbnail;
                    filled.Add("thumbnail");
                }
            }

            return filled;
        }

        private static bool HasTitleAndRealAuthor(Book book) =>
            !string.IsNullOrWhiteSpace(book.Title)
            && !string.IsNullOrWhiteSpace(book.Author)
            && !string.Equals(book.Author.Trim(), UnknownAuthor, StringComparison.OrdinalIgnoreCase);

        private static bool AuthorMatches(GoogleBooksVolumeDto volume, string author)
        {
            var authors = volume.VolumeInfo?.Authors;
            if (authors == null || authors.Length == 0) return false;

            // A stored author may be a full list ("A, B"); its primary author is enough to match.
            var wanted = author.Trim();
            var primary = BookAuthors.Primary(author);
            return authors.Any(a =>
                string.Equals(a?.Trim(), wanted, StringComparison.OrdinalIgnoreCase)
                || string.Equals(a?.Trim(), primary, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Same author once spacing, punctuation, accents and name order are ignored, or the same
        /// surname and first initial ("Ursula K. Le Guin" / "Ursula Le Guin"); and the same title
        /// once the series suffix is ignored. A subtitle may be missing on one side. A shared
        /// surname alone is not enough: "Dune" by Brian Herbert is not "Dune" by Frank Herbert.
        /// </summary>
        internal static bool NormalizedMatch(GoogleBooksVolumeDto volume, Book book)
        {
            var info = volume.VolumeInfo;
            if (info?.Authors == null || info.Authors.Length == 0) return false;

            var authorKey = BookTextNormalizer.AuthorKey(book.Author);
            var surnameKey = BookTextNormalizer.SurnameKey(book.Author);
            var wordsKey = BookTextNormalizer.AuthorWordsKey(book.Author);
            if (authorKey.Length == 0) return false;

            var sameAuthor = info.Authors.Any(a =>
            {
                var otherKey = BookTextNormalizer.AuthorKey(a);
                if (otherKey.Length == 0) return false;

                return otherKey == authorKey
                    || BookTextNormalizer.AuthorWordsKey(a) == wordsKey
                    || (surnameKey.Length > 0
                        && BookTextNormalizer.SurnameKey(a) == surnameKey
                        && otherKey[0] == authorKey[0]);
            });
            if (!sameAuthor) return false;

            var bookTitle = BookTextNormalizer.TitleKey(book.Title);
            var bookMainTitle = BookTextNormalizer.ShortTitleKey(book.Title);
            if (bookTitle.Length == 0) return false;

            var volumeTitle = BookTextNormalizer.TitleKey(info.Title);
            var volumeMainTitle = BookTextNormalizer.ShortTitleKey(info.Title);
            var volumeFullTitle = BookTextNormalizer.TitleKey($"{info.Title} {info.Subtitle}");
            if (volumeTitle.Length == 0) return false;

            return volumeTitle == bookTitle
                || volumeFullTitle == bookTitle
                || volumeTitle == bookMainTitle
                || volumeMainTitle == bookTitle;
        }
    }
}
