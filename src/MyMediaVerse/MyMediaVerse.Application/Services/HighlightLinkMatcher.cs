using Microsoft.EntityFrameworkCore;
using MyMediaVerse.Application.Interfaces;
using MyMediaVerse.Application.Utilities;
using MyMediaVerse.Domain.Entities;

namespace MyMediaVerse.Application.Services
{
    /// <summary>
    /// The single shared strategy for matching a highlight to its source media.
    /// Order: source URL(s) — anchored equality against every stored form of the
    /// normalized comparison key (scheme/www/trailing-slash variants) — then title
    /// for article highlights, then the Readwise book id, then title+author for
    /// book highlights (exact first, then the normalized comparison every book-creating
    /// path uses). All comparisons are case-insensitive. Returns at most one
    /// match (article wins over book, mirroring the two FK columns).
    /// </summary>
    public static class HighlightLinkMatcher
    {
        public sealed class Match
        {
            public Article? Article { get; init; }
            public Book? Book { get; init; }
            public bool HasMatch => Article != null || Book != null;
        }

        public static async Task<Match> ResolveAsync(
            IApplicationDbContext context,
            IEnumerable<string?> candidateUrls,
            string? title,
            string? author,
            string? category,
            int? readwiseBookId = null)
        {
            var normalizedCategory = category?.ToLowerInvariant();

            var article = await FindArticleByUrlsAsync(context, candidateUrls);

            // Fallback: match articles by exact title when no URL matched
            if (article == null &&
                normalizedCategory == "articles" &&
                !string.IsNullOrEmpty(title))
            {
                var loweredTitle = title.ToLower();
                article = await context.Articles
                    .FirstOrDefaultAsync(a => a.Title.ToLower() == loweredTitle);
            }

            if (article != null)
            {
                return new Match { Article = article };
            }

            if (readwiseBookId.HasValue)
            {
                var bookById = await context.Books
                    .FirstOrDefaultAsync(b => b.ReadwiseBookId == readwiseBookId.Value);
                if (bookById != null)
                {
                    return new Match { Book = bookById };
                }
            }

            // Book highlights fall back to exact title + author. Supplementals (popular
            // highlights Readwise adds for books in the library) go to the same book.
            var isSupplemental = normalizedCategory == SupplementalsCategory;
            if ((normalizedCategory == "books" || isSupplemental) &&
                !string.IsNullOrEmpty(title) &&
                !string.IsNullOrEmpty(author))
            {
                var loweredTitle = title.ToLower();
                var loweredAuthor = author.ToLower();
                var book = await context.Books
                    .FirstOrDefaultAsync(b =>
                        b.Title.ToLower() == loweredTitle &&
                        b.Author != null && b.Author.ToLower() == loweredAuthor);
                if (book != null)
                {
                    return new Match { Book = book };
                }
            }

            // The same book written differently ("Lu, Marie" / "Marie Lu", a series suffix,
            // a subtitle on one side) still links to the stored copy instead of a new stub.
            if (normalizedCategory == "books")
            {
                var book = await BookDuplicateFinder.FindByNormalizedTitleAuthorAsync(context.Books, title, author);
                if (book != null)
                {
                    return new Match { Book = book };
                }
            }

            if (isSupplemental && !string.IsNullOrWhiteSpace(title))
            {
                var book = await FindSupplementalBookAsync(context, title, author);
                if (book != null)
                {
                    return new Match { Book = book };
                }
            }

            return new Match();
        }

        public const string SupplementalsCategory = "supplementals";

        /// <summary>Readwise's source name for a Kindle "My Clippings.txt" upload.</summary>
        public const string ClippingsSource = "clippings";

        internal const int TitleKeyLength = 40;
        internal const int MinTitleKeyLength = 8;

        /// <summary>
        /// The item that already holds highlights from this Readwise source, if any. An item a
        /// person moved the highlights to, or renamed since, keeps receiving that source's new
        /// highlights. When highlights sit on more than one item, the one holding the most wins.
        /// </summary>
        public static async Task<Match> FindItemHoldingSourceHighlightsAsync(
            IApplicationDbContext context, int readwiseBookId)
        {
            var links = await context.Highlights
                .Where(h => h.ReadwiseBookId == readwiseBookId && (h.ArticleId != null || h.BookId != null))
                .Select(h => new { h.ArticleId, h.BookId })
                .ToListAsync();

            var top = links
                .GroupBy(l => l)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key.ArticleId == null)
                .Select(g => g.Key)
                .FirstOrDefault();

            if (top?.ArticleId != null)
            {
                var article = await context.Articles.FirstOrDefaultAsync(a => a.Id == top.ArticleId);
                if (article != null) return new Match { Article = article };
            }

            if (top?.BookId != null)
            {
                var book = await context.Books.FirstOrDefaultAsync(b => b.Id == top.BookId);
                if (book != null) return new Match { Book = book };
            }

            return new Match();
        }

        /// <summary>
        /// Finds the one article whose title is the same once only letters and digits are
        /// compared (first <see cref="TitleKeyLength"/> characters), for sources that arrive
        /// without a URL and with a reformatted title, such as "My Clippings" uploads. Titles
        /// shorter than <see cref="MinTitleKeyLength"/> characters are never matched. When
        /// several articles share the title, the author decides; with no single author match
        /// no guess is made.
        /// </summary>
        public static async Task<Article?> FindArticleByTitleKeyAsync(
            IApplicationDbContext context, string? title, string? author)
        {
            var key = TitleKey(title);
            if (key.Length < MinTitleKeyLength)
            {
                return null;
            }

            var articles = await context.Articles
                .Select(a => new { a.Id, a.Title, a.Author })
                .ToListAsync();

            var sameTitle = articles.Where(a => TitleKey(a.Title) == key).ToList();
            if (sameTitle.Count > 1)
            {
                var authorKey = BookTextNormalizer.AuthorKey(author);
                sameTitle = authorKey.Length == 0
                    ? sameTitle.Take(0).ToList()
                    : sameTitle.Where(a => BookTextNormalizer.AuthorKey(a.Author) == authorKey).ToList();
            }

            if (sameTitle.Count != 1)
            {
                return null;
            }

            var id = sameTitle[0].Id;
            return await context.Articles.FirstOrDefaultAsync(a => a.Id == id);
        }

        private static string TitleKey(string? title)
        {
            var key = BookTextNormalizer.LettersAndDigits(title);
            return key.Length <= TitleKeyLength ? key : key[..TitleKeyLength];
        }

        /// <summary>
        /// Readwise gives supplementals a short title ("The Woman Warrior") while the library
        /// copy often carries a subtitle or series ("The Woman Warrior: Memoirs of ...",
        /// "Binti (Binti, #1)"), and author names can be written either way round. Candidates
        /// are books whose title equals the short title or extends it with ":" or " (", and
        /// whose author contains the first author's surname. An exact title wins; otherwise
        /// only a single candidate is accepted, so a book stored twice is never guessed at.
        /// </summary>
        private static async Task<Book?> FindSupplementalBookAsync(
            IApplicationDbContext context, string title, string? author)
        {
            var surname = SurnameOf(author);
            if (surname == null)
            {
                return null;
            }

            var loweredTitle = title.Trim().ToLower();
            var colonPrefix = loweredTitle + ":";
            var parenPrefix = loweredTitle + " (";

            var candidates = await context.Books
                .Where(b => b.Author != null && b.Author.ToLower().Contains(surname) &&
                    (b.Title.ToLower() == loweredTitle ||
                     b.Title.ToLower().StartsWith(colonPrefix) ||
                     b.Title.ToLower().StartsWith(parenPrefix)))
                .Take(10)
                .ToListAsync();

            var exact = candidates.Where(b => b.Title.Trim().ToLower() == loweredTitle).ToList();
            if (exact.Count == 1)
            {
                return exact[0];
            }

            return exact.Count == 0 && candidates.Count == 1 ? candidates[0] : null;
        }

        /// <summary>
        /// The first listed author's surname, lowercased: "Lois Lowry" → "lowry",
        /// "Salerno, Steve" → "salerno", "Plato and Benjamin Jowett" → "plato".
        /// </summary>
        internal static string? SurnameOf(string? author)
        {
            if (string.IsNullOrWhiteSpace(author))
            {
                return null;
            }

            var first = author.Split(new[] { ",", " and ", "&", ";" }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
            var words = first.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var surname = words.Length == 0 ? null : words[^1].ToLower();
            return surname is { Length: >= 2 } ? surname : null;
        }

        private static async Task<Article?> FindArticleByUrlsAsync(
            IApplicationDbContext context,
            IEnumerable<string?> candidateUrls)
        {
            foreach (var url in candidateUrls.Where(u => !string.IsNullOrEmpty(u)).Distinct())
            {
                // The comparison key is scheme-less, www-less, lowercase, no trailing slash.
                var key = UrlNormalizer.GetComparisonKey(url);
                if (key.Length == 0)
                {
                    continue;
                }

                var storedForms = new List<string>();
                foreach (var prefix in new[] { "", "http://", "https://", "http://www.", "https://www." })
                {
                    storedForms.Add(prefix + key);
                    storedForms.Add(prefix + key + "/");
                }

                var article = await context.Articles
                    .FirstOrDefaultAsync(a => a.Link != null && storedForms.Contains(a.Link.ToLower()));

                if (article != null)
                {
                    return article;
                }
            }

            return null;
        }
    }
}
