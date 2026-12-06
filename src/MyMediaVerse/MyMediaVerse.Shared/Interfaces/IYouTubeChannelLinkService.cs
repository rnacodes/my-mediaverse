using MyMediaVerse.Shared.DTOs.YouTube;

namespace MyMediaVerse.Shared.Interfaces
{
    /// <summary>
    /// Keeps stored YouTube videos connected to their channels.
    /// </summary>
    public interface IYouTubeChannelLinkService
    {
        /// <summary>
        /// Two steps. Fill: stored YouTube videos with no channel id are looked up on YouTube
        /// (50 per request, one quota unit each), up to <paramref name="limit"/> videos; what
        /// YouTube returns is applied the same way the refresh run applies it. Link: every video
        /// with no channel whose channel id matches a stored channel is linked to it; this needs
        /// no quota and covers the whole library. An existing link is never replaced.
        /// </summary>
        /// <param name="limit">Maximum videos to look up on YouTube in this run (default: 500)</param>
        /// <returns>The run's report, plus the ids of the videos that changed.</returns>
        Task<ChangedItemsResult<YouTubeChannelLinkResultDto>> LinkChannelsAsync(
            int limit = 500,
            CancellationToken cancellationToken = default);
    }
}
