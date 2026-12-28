using MyMediaVerse.Domain.Entities;

namespace MyMediaVerse.Infrastructure.Services.Search
{
    /// <summary>
    /// The topics and genres a mixlist is searchable by: the ones set on the mixlist itself,
    /// followed by the ones its media items carry. Each name appears once.
    /// </summary>
    public static class MixlistSearchTags
    {
        public static List<string> Topics(Mixlist mixlist) => Merge(
            mixlist.Topics.Select(t => t.Name),
            mixlist.MediaItems.SelectMany(mi => mi.Topics.Select(t => t.Name)));

        public static List<string> Genres(Mixlist mixlist) => Merge(
            mixlist.Genres.Select(g => g.Name),
            mixlist.MediaItems.SelectMany(mi => mi.Genres.Select(g => g.Name)));

        private static List<string> Merge(IEnumerable<string> own, IEnumerable<string> fromItems) => own
            .Concat(fromItems)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
