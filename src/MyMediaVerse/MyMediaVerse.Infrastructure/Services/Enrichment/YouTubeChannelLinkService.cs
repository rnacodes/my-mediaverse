using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyMediaVerse.Application.Helpers;
using MyMediaVerse.Application.Interfaces;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Shared.DTOs.YouTube;
using MyMediaVerse.Shared.Exceptions;
using MyMediaVerse.Shared.Interfaces;

namespace MyMediaVerse.Infrastructure.Services.Enrichment
{
    /// <summary>
    /// Fills the publishing channel on stored YouTube videos that lack it, then links unlinked
    /// videos to their stored channels. The safety net behind the links made at import time;
    /// meant to run nightly.
    /// </summary>
    public class YouTubeChannelLinkService : IYouTubeChannelLinkService
    {
        // YouTube accepts at most 50 ids per videos request.
        public const int VideoBatchSize = 50;

        private const string YouTubePlatformLower = "youtube";

        private readonly IApplicationDbContext _context;
        private readonly IYouTubeApiClient _youTubeApiClient;
        private readonly ILogger<YouTubeChannelLinkService> _logger;

        public YouTubeChannelLinkService(
            IApplicationDbContext context,
            IYouTubeApiClient youTubeApiClient,
            ILogger<YouTubeChannelLinkService> logger)
        {
            _context = context;
            _youTubeApiClient = youTubeApiClient;
            _logger = logger;
        }

        /// <inheritdoc />
        public async Task<ChangedItemsResult<YouTubeChannelLinkResultDto>> LinkChannelsAsync(
            int limit = 500,
            CancellationToken cancellationToken = default)
        {
            var result = new YouTubeChannelLinkResultDto { StartedAt = DateTime.UtcNow };
            var changedIds = new List<Guid>();

            try
            {
                // Never-checked videos first; one YouTube no longer returns moves to the back
                // (its check time is stamped), so it can't hold up the rest.
                var missing = await MissingChannel()
                    .OrderBy(v => v.YouTubeRefreshedAt != null)
                    .ThenBy(v => v.YouTubeRefreshedAt)
                    .Take(limit)
                    .ToListAsync(cancellationToken);

                var storedChannelIds = await LoadStoredChannelIdsAsync(cancellationToken);

                await FillAsync(missing, storedChannelIds, result, changedIds, cancellationToken);
                await _context.SaveChangesAsync(CancellationToken.None);

                await LinkAsync(result, changedIds, cancellationToken);
                await _context.SaveChangesAsync(CancellationToken.None);

                result.RemainingCount = await MissingChannel().CountAsync(CancellationToken.None);
                result.CompletedAt = DateTime.UtcNow;

                _logger.LogInformation(
                    "YouTube channel links complete. Filled: {Filled}, linked: {Linked}, not found: {NotFound}, failed: {Failed}, remaining: {Remaining}, quota exceeded: {QuotaExceeded}",
                    result.FilledCount, result.LinkedCount, result.NotFoundCount, result.FailedCount,
                    result.RemainingCount, result.QuotaExceeded);
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.ErrorMessage = $"YouTube channel link run failed: {ex.Message}";
                _logger.LogError(ex, "YouTube channel link run failed");
            }

            return new ChangedItemsResult<YouTubeChannelLinkResultDto>(result, changedIds.Distinct().ToList());
        }

        private IQueryable<Video> MissingChannel() => _context.Videos
            .Where(v => v.Platform.ToLower() == YouTubePlatformLower)
            .Where(v => v.ExternalId != null && v.ExternalId != "")
            .Where(v => v.ChannelExternalId == null);

        private async Task FillAsync(
            List<Video> videos, Dictionary<string, Guid> storedChannelIds,
            YouTubeChannelLinkResultDto result, List<Guid> changedIds, CancellationToken cancellationToken)
        {
            foreach (var batch in videos.Chunk(VideoBatchSize))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    result.Warnings.Add("The run was canceled before every video was looked up.");
                    return;
                }

                List<YouTubeVideoDto> found;
                try
                {
                    found = await _youTubeApiClient.GetVideosAsync(batch.Select(v => v.ExternalId!).ToList());
                }
                catch (YouTubeQuotaExceededException)
                {
                    result.QuotaExceeded = true;
                    result.Warnings.Add(
                        "YouTube's daily quota ran out before every video was looked up. What was filled so far is saved and linking still ran; the rest are tried next run.");
                    _logger.LogWarning("YouTube channel fill stopped: the daily quota is used up");
                    return;
                }
                catch (Exception ex) when (ex is not YouTubeNotConfiguredException)
                {
                    result.FailedCount += batch.Length;
                    result.AddError(
                        $"Failed to look up a batch of {batch.Length} videos starting with '{batch[0].Title}': {ex.Message}");
                    _logger.LogWarning(ex, "Failed to look up a batch of {Count} videos", batch.Length);
                    continue;
                }

                // YouTube leaves out what it no longer has and promises no order.
                var byId = new Dictionary<string, YouTubeVideoDto>(StringComparer.Ordinal);
                foreach (var youTube in found.Where(v => !string.IsNullOrEmpty(v.Id)))
                {
                    byId.TryAdd(youTube.Id!, youTube);
                }

                foreach (var video in batch)
                {
                    if (byId.TryGetValue(video.ExternalId!, out var youTube))
                    {
                        var channelExternalId = youTube.Snippet?.ChannelId;
                        Guid? storedChannelId =
                            channelExternalId != null && storedChannelIds.TryGetValue(channelExternalId, out var id)
                                ? id
                                : null;
                        var wasLinked = video.ChannelId != null;

                        if (YouTubeMetadataApplier.Apply(video, youTube, storedChannelId))
                        {
                            changedIds.Add(video.Id);
                        }
                        if (video.ChannelExternalId != null) result.FilledCount++;
                        if (!wasLinked && video.ChannelId != null) result.LinkedCount++;
                    }
                    else
                    {
                        result.NotFoundCount++;
                        result.Warnings.Add(
                            $"YouTube no longer returns the video '{video.Title}' (id {video.ExternalId}); it was deleted or made private, so its channel is unknown. The video was kept.");
                    }

                    // Applied or checked: either way it goes to the back of the queue.
                    video.YouTubeRefreshedAt = DateTime.UtcNow;
                }
            }
        }

        private async Task LinkAsync(
            YouTubeChannelLinkResultDto result, List<Guid> changedIds, CancellationToken cancellationToken)
        {
            var pairs = await (
                    from video in _context.Videos
                    where video.ChannelId == null && video.ChannelExternalId != null
                    join channel in _context.YouTubeChannels on video.ChannelExternalId equals channel.ChannelExternalId
                    select new { Video = video, ChannelId = channel.Id })
                .ToListAsync(cancellationToken);

            foreach (var pair in pairs.Where(p => p.Video.ChannelId == null))
            {
                pair.Video.ChannelId = pair.ChannelId;
                changedIds.Add(pair.Video.Id);
                result.LinkedCount++;
            }
        }

        private async Task<Dictionary<string, Guid>> LoadStoredChannelIdsAsync(CancellationToken cancellationToken)
        {
            var stored = await _context.YouTubeChannels
                .Where(c => c.ChannelExternalId != "")
                .Select(c => new { c.ChannelExternalId, c.Id })
                .ToListAsync(cancellationToken);

            var byExternalId = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var channel in stored)
            {
                byExternalId.TryAdd(channel.ChannelExternalId, channel.Id);
            }
            return byExternalId;
        }
    }
}
