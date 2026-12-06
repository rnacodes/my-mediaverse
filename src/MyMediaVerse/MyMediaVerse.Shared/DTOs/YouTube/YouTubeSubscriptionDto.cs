using System.Text.Json.Serialization;

namespace MyMediaVerse.Shared.DTOs.YouTube
{
    /// <summary>One page of subscriptions.list, as YouTube sends it.</summary>
    public class YouTubeSubscriptionListResponseDto
    {
        [JsonPropertyName("nextPageToken")]
        public string? NextPageToken { get; set; }

        [JsonPropertyName("items")]
        public List<YouTubeSubscriptionDto>? Items { get; set; }
    }

    /// <summary>A subscription: the subscribed channel is in <c>snippet.resourceId.channelId</c>.</summary>
    public class YouTubeSubscriptionDto
    {
        /// <summary>The subscription's own id, not the channel's.</summary>
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("snippet")]
        public YouTubeSubscriptionSnippetDto? Snippet { get; set; }
    }

    public class YouTubeSubscriptionSnippetDto
    {
        /// <summary>The subscribed channel's name.</summary>
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        /// <summary>When the subscription was made.</summary>
        [JsonPropertyName("publishedAt")]
        public DateTime? PublishedAt { get; set; }

        [JsonPropertyName("resourceId")]
        public YouTubeResourceIdDto? ResourceId { get; set; }

        [JsonPropertyName("thumbnails")]
        public YouTubeThumbnailsDto? Thumbnails { get; set; }
    }

    /// <summary>
    /// A channel the connected account subscribes to, as the import page lists it.
    /// </summary>
    public class YouTubeMySubscriptionDto
    {
        /// <summary>The subscribed channel's YouTube id.</summary>
        public required string ChannelId { get; set; }

        public string? Title { get; set; }

        public string? ThumbnailUrl { get; set; }

        public DateTime? SubscribedAt { get; set; }

        /// <summary>The MMV channel id when this channel is already in the library.</summary>
        public Guid? ImportedId { get; set; }
    }
}
