using Microsoft.EntityFrameworkCore;
using MyMediaVerse.Application.Interfaces;
using MyMediaVerse.Domain.Entities;

namespace MyMediaVerse.Application.Helpers
{
    /// <summary>
    /// Links stored videos to their channel by the YouTube channel id each video carries, so a
    /// channel imported after its videos still picks all of them up. An existing link is never
    /// replaced. The caller saves.
    /// </summary>
    public static class YouTubeChannelLinker
    {
        /// <summary>
        /// Links every stored video published by <paramref name="channel"/> that has no channel yet.
        /// </summary>
        /// <returns>The ids of the videos that were linked.</returns>
        public static async Task<List<Guid>> LinkStoredVideosAsync(
            IApplicationDbContext context,
            YouTubeChannel channel,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(channel.ChannelExternalId))
            {
                return new List<Guid>();
            }

            var videos = await context.Videos
                .Where(v => v.ChannelId == null && v.ChannelExternalId == channel.ChannelExternalId)
                .ToListAsync(cancellationToken);

            var linked = new List<Guid>();
            // Checked again in memory: a tracked video linked earlier in the same unit of work
            // still reads as unlinked in the database.
            foreach (var video in videos.Where(v => v.ChannelId == null))
            {
                video.ChannelId = channel.Id;
                linked.Add(video.Id);
            }

            return linked;
        }
    }
}
