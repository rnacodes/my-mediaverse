using System.Text.Json.Serialization;

namespace MyMediaVerse.DTOs
{
    /// <summary>
    /// Request body for POST api/podcast/episodes/from-feed/bulk: several items of one series' feed,
    /// each identified by its guid, or by its audio URL when the feed gives no guid.
    /// </summary>
    public class ImportPodcastEpisodesFromFeedDto
    {
        [JsonPropertyName("seriesId")]
        public Guid SeriesId { get; set; }

        [JsonPropertyName("items")]
        public List<PodcastFeedItemRefDto> Items { get; set; } = new();
    }

    public class PodcastFeedItemRefDto
    {
        [JsonPropertyName("guid")]
        public string? Guid { get; set; }

        [JsonPropertyName("audioUrl")]
        public string? AudioUrl { get; set; }
    }

    /// <summary>What a bulk feed-episode import did, item by item.</summary>
    public class PodcastFeedBulkImportResultDto
    {
        [JsonPropertyName("seriesId")]
        public Guid SeriesId { get; set; }

        [JsonPropertyName("createdCount")]
        public int CreatedCount { get; set; }

        [JsonPropertyName("existingCount")]
        public int ExistingCount { get; set; }

        [JsonPropertyName("failedCount")]
        public int FailedCount { get; set; }

        [JsonPropertyName("items")]
        public List<PodcastFeedBulkImportItemDto> Items { get; set; } = new();
    }

    public class PodcastFeedBulkImportItemDto
    {
        [JsonPropertyName("guid")]
        public string? Guid { get; set; }

        [JsonPropertyName("audioUrl")]
        public string? AudioUrl { get; set; }

        /// <summary>"created", "existing" or "failed".</summary>
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("episodeId")]
        public Guid? EpisodeId { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }
}
