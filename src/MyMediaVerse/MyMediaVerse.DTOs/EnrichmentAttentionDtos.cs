using System.Text.Json.Serialization;
using MyMediaVerse.Domain.Entities;

namespace MyMediaVerse.DTOs
{
    /// <summary>One item whose latest enrichment attempt did not finish cleanly, or that is set to be skipped.</summary>
    public class EnrichmentAttentionItemDto
    {
        [JsonPropertyName("id")]
        public Guid Id { get; set; }

        /// <summary>A media type name ("Book", "Podcast", ...) or "Note".</summary>
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        /// <summary>Note slug; null for media items.</summary>
        [JsonPropertyName("slug")]
        public string? Slug { get; set; }

        /// <summary>The latest outcome; null when the item is skipped and was never attempted.</summary>
        [JsonPropertyName("outcome")]
        public EnrichmentOutcome? Outcome { get; set; }

        [JsonPropertyName("reason")]
        public string? Reason { get; set; }

        [JsonPropertyName("lastAttemptAt")]
        public DateTime? LastAttemptAt { get; set; }

        [JsonPropertyName("notFoundCount")]
        public int NotFoundCount { get; set; }

        [JsonPropertyName("skipEnrichment")]
        public bool SkipEnrichment { get; set; }
    }

    /// <summary>A filter value and how many listed items carry it.</summary>
    public class EnrichmentAttentionFacetDto
    {
        [JsonPropertyName("value")]
        public string Value { get; set; } = string.Empty;

        [JsonPropertyName("count")]
        public int Count { get; set; }
    }

    public class EnrichmentAttentionListDto
    {
        /// <summary>The requested page of the filtered list, most recent attempt first.</summary>
        [JsonPropertyName("items")]
        public List<EnrichmentAttentionItemDto> Items { get; set; } = new();

        /// <summary>Items matching the filters, across all pages.</summary>
        [JsonPropertyName("totalCount")]
        public int TotalCount { get; set; }

        [JsonPropertyName("page")]
        public int Page { get; set; }

        [JsonPropertyName("pageSize")]
        public int PageSize { get; set; }

        /// <summary>Every type on the unfiltered list, for the type filter.</summary>
        [JsonPropertyName("types")]
        public List<EnrichmentAttentionFacetDto> Types { get; set; } = new();

        /// <summary>Every reason on the unfiltered list, for the reason filter.</summary>
        [JsonPropertyName("reasons")]
        public List<EnrichmentAttentionFacetDto> Reasons { get; set; } = new();
    }

    public class SetSkipEnrichmentDto
    {
        /// <summary>True to leave the item out of scheduled runs, false to put it back.</summary>
        [JsonPropertyName("skip")]
        public bool Skip { get; set; }
    }
}
