using System.Text.RegularExpressions;
using MyMediaVerse.Shared.DTOs.Podcasts;

namespace MyMediaVerse.Application.Utilities
{
    /// <summary>
    /// Matches feed items against the episode browser's search box. Three shapes are understood:
    /// "S2E5" (season and episode number), "212" or "#212" (episode number, or the number in the title),
    /// and plain words, each of which must appear in the title or description. Case is ignored.
    /// </summary>
    public sealed partial class PodcastFeedEpisodeSearch
    {
        private readonly int? _season;
        private readonly int? _episode;
        private readonly string? _number;
        private readonly string[] _words;

        private PodcastFeedEpisodeSearch(int? season, int? episode, string? number, string[] words)
        {
            _season = season;
            _episode = episode;
            _number = number;
            _words = words;
        }

        public static PodcastFeedEpisodeSearch Create(string? search)
        {
            var text = search?.Trim() ?? string.Empty;

            var seasonEpisode = SeasonEpisodePattern().Match(text);
            if (seasonEpisode.Success)
                return new PodcastFeedEpisodeSearch(
                    int.Parse(seasonEpisode.Groups[1].Value), int.Parse(seasonEpisode.Groups[2].Value), null, []);

            var number = NumberPattern().Match(text);
            if (number.Success)
                return new PodcastFeedEpisodeSearch(null, int.Parse(number.Groups[1].Value), number.Groups[1].Value, []);

            return new PodcastFeedEpisodeSearch(null, null, null,
                text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        public bool IsMatch(FeedEpisode item)
        {
            if (_season != null)
                return item.SeasonNumber == _season && item.EpisodeNumber == _episode;

            if (_number != null)
                return item.EpisodeNumber == _episode || ContainsNumber(item.Title, _number);

            return _words.All(word =>
                (item.Title?.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false)
                || (item.Description?.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        // "12" should find "Episode 12:" but not "Episode 212".
        private static bool ContainsNumber(string? title, string number) =>
            title != null && Regex.IsMatch(title, $@"(?<!\d){Regex.Escape(number)}(?!\d)");

        [GeneratedRegex(@"^s\s*(\d{1,4})\s*e\s*(\d{1,5})$", RegexOptions.IgnoreCase)]
        private static partial Regex SeasonEpisodePattern();

        [GeneratedRegex(@"^#?(\d{1,5})$")]
        private static partial Regex NumberPattern();
    }
}
