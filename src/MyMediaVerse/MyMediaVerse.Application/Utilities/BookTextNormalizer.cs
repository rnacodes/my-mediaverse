using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MyMediaVerse.Application.Utilities
{
    /// <summary>
    /// Comparison keys for book titles and authors, so the same book written two ways
    /// ("J.D. Robb" / "Robb, J. D.", "Naked in Death" / "Naked in Death (In Death, #1)")
    /// compares equal. The keys are for matching only and are never stored or shown.
    /// </summary>
    public static partial class BookTextNormalizer
    {
        private const string UnknownAuthor = "Unknown Author";

        private static readonly string[] AuthorListSeparators = { " and ", " & ", ";" };

        private static readonly HashSet<string> NameSuffixes = new(StringComparer.OrdinalIgnoreCase)
        {
            "jr", "jr.", "sr", "sr.", "ii", "iii", "iv", "phd", "ph.d.", "md", "m.d."
        };

        // A trailing "(Series, #1)", "(Series Book 2)", "(Series Vol. 3)" or "(Series 4)".
        [GeneratedRegex(@"\s*\((?:[^()]*#\s*\d+[^()]*|[^()]*\b(?:book|vol(?:ume)?\.?)\s*\d+[^()]*|[^()\d]*[^()\d\s]\s+\d{1,2})\)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SeriesSuffix();

        [GeneratedRegex(@"\s+")]
        private static partial Regex Whitespace();

        /// <summary>
        /// The first listed author in "First Last" order with single spaces:
        /// "Lu,  Marie" → "Marie Lu", "Stephen King and Peter Straub" → "Stephen King",
        /// "Neil Gaiman, Terry Pratchett" → "Neil Gaiman". Null for a blank or unknown author.
        /// </summary>
        public static string? PrimaryAuthor(string? author)
        {
            if (string.IsNullOrWhiteSpace(author)) return null;

            var cleaned = Whitespace().Replace(author, " ").Trim();
            if (cleaned.Length == 0 || string.Equals(cleaned, UnknownAuthor, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var first = cleaned.Split(AuthorListSeparators, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
            var parts = first.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) return null;

            // "Last, First": one word before the comma and a short given name after it.
            // Anything else with a comma is a list of authors, and the first one is kept.
            var isLastFirst = parts.Length == 2
                && !parts[0].Contains(' ')
                && parts[1].Split(' ').Length <= 2
                && !NameSuffixes.Contains(parts[1]);

            return isLastFirst ? $"{parts[1]} {parts[0]}" : parts[0];
        }

        /// <summary>
        /// Key for the whole first author's name: "J. D. Robb", "J.D. Robb" and "Robb, JD"
        /// all give "jdrobb". Empty when there is no usable author.
        /// </summary>
        public static string AuthorKey(string? author) => LettersAndDigits(PrimaryAuthor(author));

        /// <summary>
        /// Key for the first author's surname: "Charlotte Brontë" → "bronte",
        /// "King, Martin Luther" → "king". Empty when there is no usable author.
        /// </summary>
        public static string SurnameKey(string? author) => LettersAndDigits(SurnameWord(author));

        /// <summary>
        /// The first author's surname as written, lowercased, for narrowing a database
        /// query with a "contains" filter. Null when there is no usable author.
        /// </summary>
        public static string? SurnameForSearch(string? author) => SurnameWord(author)?.ToLowerInvariant();

        /// <summary>
        /// Key for the title without a trailing series suffix:
        /// "Identity (Eyes Wide Open, #1)" → "identity". Empty for a blank title.
        /// </summary>
        public static string TitleKey(string? title) => LettersAndDigits(WithoutSeriesSuffix(title));

        /// <summary>
        /// Key for the title without its series suffix and without the subtitle after ":".
        /// Equals <see cref="TitleKey"/> when the title has no subtitle.
        /// </summary>
        public static string ShortTitleKey(string? title)
        {
            var withoutSeries = WithoutSeriesSuffix(title);
            var colon = withoutSeries.IndexOf(':');
            var shortKey = colon <= 0 ? string.Empty : LettersAndDigits(withoutSeries[..colon]);
            return shortKey.Length == 0 ? LettersAndDigits(withoutSeries) : shortKey;
        }

        /// <summary>
        /// The title as written, without a trailing series suffix and with single spaces:
        /// "Naked in Death (In Death, #1)" → "Naked in Death". For sending to a catalog search.
        /// </summary>
        public static string TitleWithoutSeries(string? title) =>
            Whitespace().Replace(WithoutSeriesSuffix(title), " ").Trim();

        /// <summary>
        /// The part of the title before the first ":", or the whole title when it has no subtitle.
        /// </summary>
        public static string TitleWithoutSubtitle(string? title)
        {
            var withoutSeries = TitleWithoutSeries(title);
            var colon = withoutSeries.IndexOf(':');
            var main = colon <= 0 ? string.Empty : withoutSeries[..colon].Trim();
            return main.Length == 0 ? withoutSeries : main;
        }

        /// <summary>
        /// Key for one person's name that ignores word order: "Petzold Charles" and
        /// "Charles Petzold" give the same key. Empty when there is no usable author.
        /// </summary>
        public static string AuthorWordsKey(string? author)
        {
            var primary = PrimaryAuthor(author);
            if (primary == null) return string.Empty;

            var words = primary.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(LettersAndDigits)
                .Where(w => w.Length > 0)
                .OrderBy(w => w, StringComparer.Ordinal);
            return string.Join(' ', words);
        }

        private static string WithoutSeriesSuffix(string? title)
        {
            if (string.IsNullOrWhiteSpace(title)) return string.Empty;

            var stripped = SeriesSuffix().Replace(title, string.Empty);
            return string.IsNullOrWhiteSpace(stripped) ? title : stripped;
        }

        private static string? SurnameWord(string? author)
        {
            var primary = PrimaryAuthor(author);
            if (primary == null) return null;

            var words = primary.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var i = words.Length - 1; i >= 0; i--)
            {
                var word = words[i].Trim(',');
                if (i > 0 && NameSuffixes.Contains(word)) continue;
                return word.Length >= 2 ? word : null;
            }

            return null;
        }

        /// <summary>Lowercase letters and digits only, with accents folded ("Brontë" → "bronte").</summary>
        public static string LettersAndDigits(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            var builder = new StringBuilder(value.Length);
            foreach (var ch in value.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(ch)) builder.Append(char.ToLowerInvariant(ch));
            }

            return builder.ToString();
        }
    }
}
