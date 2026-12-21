using System.Text.RegularExpressions;

namespace MyMediaVerse.Application.Utilities
{
    /// <summary>A series read from a title such as "The Golem's Eye (Bartimaeus, #2)".</summary>
    /// <param name="TitleWithoutSeries">The title with the series suffix removed.</param>
    /// <param name="SeriesName">The series name, e.g. "Bartimaeus".</param>
    /// <param name="Position">The position as written: "2", "0.5" or a range such as "1-2".</param>
    public record BookSeriesInfo(string TitleWithoutSeries, string SeriesName, string Position);

    /// <summary>
    /// Reads the series that Goodreads appends to a title in parentheses:
    /// "(Series, #1)", "(Series #1)", "(Series, #0.5)", "(Series, #1-2)". When two series
    /// are listed ("(Mageri, #1; Mageriverse #1)") the first numbered one is used.
    /// </summary>
    public static partial class BookSeriesParser
    {
        [GeneratedRegex(@"^(?<title>.*\S)\s*\((?<inner>[^()]*#[^()]*)\)\s*$")]
        private static partial Regex TrailingSeries();

        [GeneratedRegex(@"^(?<name>.+?)\s*,?\s*#\s*(?<position>\d+(?:\.\d+)?(?:\s*-\s*\d+(?:\.\d+)?)?)")]
        private static partial Regex NameAndPosition();

        /// <summary>Returns the series in the title, or null when the title has no numbered series suffix.</summary>
        public static BookSeriesInfo? Parse(string? title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;

            var suffix = TrailingSeries().Match(title);
            if (!suffix.Success) return null;

            foreach (var part in suffix.Groups["inner"].Value.Split(';', StringSplitOptions.TrimEntries))
            {
                var series = NameAndPosition().Match(part);
                if (!series.Success) continue;

                var name = series.Groups["name"].Value.Trim().TrimEnd(',').Trim();
                if (name.Length == 0) continue;

                var position = series.Groups["position"].Value.Replace(" ", string.Empty);
                return new BookSeriesInfo(suffix.Groups["title"].Value.Trim(), name, position);
            }

            return null;
        }
    }
}
