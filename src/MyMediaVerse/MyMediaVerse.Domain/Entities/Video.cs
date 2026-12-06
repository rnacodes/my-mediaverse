using System.ComponentModel.DataAnnotations;

namespace MyMediaVerse.Domain.Entities
{
    public class Video : BaseMediaItem
    {
        // Video-specific properties
        [Required]
        [StringLength(100)]
        public required string Platform { get; set; } // YouTube, Vimeo, Twitch, etc.

        /// <summary>
        /// Foreign Key to the YouTubeChannel entity (for YouTube videos only)
        /// Links this video to its parent channel, enabling channel-based organization
        /// </summary>
        public Guid? ChannelId { get; set; }

        /// <summary>
        /// Navigation property to the associated YouTube channel
        /// </summary>
        public YouTubeChannel? Channel { get; set; }

        /// <summary>
        /// The YouTube id of the channel that published this video, stored whether or not that
        /// channel is in the library. Used to link the video when its channel is imported later.
        /// </summary>
        [StringLength(100)]
        public string? ChannelExternalId { get; set; }

        /// <summary>
        /// The publishing channel's name as YouTube last reported it, so the video can show and
        /// be searched by its channel even when the channel isn't stored
        /// </summary>
        [StringLength(300)]
        public string? ChannelTitle { get; set; }

        /// <summary>
        /// Navigation property to the junction table for many-to-many relationship with YouTubePlaylists
        /// </summary>
        public ICollection<YouTubePlaylistVideo> PlaylistVideos { get; set; } = new List<YouTubePlaylistVideo>();

        [Range(0, int.MaxValue, ErrorMessage = "Length must be a positive number")]
        public int LengthInSeconds { get; set; } = 0;

        // External API identifier (for imported videos)
        [StringLength(200)]
        public string? ExternalId { get; set; }

        /// <summary>
        /// UTC timestamp of when the video was published on its platform
        /// </summary>
        public DateTime? PublishedAt { get; set; }

        /// <summary>
        /// UTC timestamp of the last time YouTube data was applied to this video (import or
        /// refresh), or the last time a refresh run checked it
        /// </summary>
        public DateTime? YouTubeRefreshedAt { get; set; }

        /// <summary>
        /// Gets the thumbnail for this video, inheriting from its channel if not set
        /// </summary>
        public string? GetEffectiveThumbnail()
        {
            // Return video-specific thumbnail if set, otherwise inherit from the channel
            return !string.IsNullOrEmpty(Thumbnail) ? Thumbnail : Channel?.Thumbnail;
        }
    }
}
