using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using MyMediaVerse.Shared.DTOs.YouTube;
using MyMediaVerse.Shared.Exceptions;
using MyMediaVerse.Shared.Interfaces;

namespace MyMediaVerse.Infrastructure.Clients.YouTube
{
    public class YouTubeApiClient : IYouTubeApiClient
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<YouTubeApiClient> _logger;
        private readonly JsonSerializerOptions _jsonOptions;
        private readonly string? _configuredApiKey;
        private readonly IYouTubeAccessTokenProvider _tokenProvider;

        public YouTubeApiClient(
            HttpClient httpClient,
            ILogger<YouTubeApiClient> logger,
            IConfiguration configuration,
            IYouTubeAccessTokenProvider tokenProvider)
        {
            _httpClient = httpClient;
            _logger = logger;
            _tokenProvider = tokenProvider;
            var apiKey = Environment.GetEnvironmentVariable("YOUTUBE_API_KEY") ??
                         configuration["ApiKeys:YouTube"];
            // The literal variable name is what an unfilled config template carries.
            _configuredApiKey = string.IsNullOrWhiteSpace(apiKey) || apiKey == "YOUTUBE_API_KEY" ? null : apiKey;
            _jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            };
        }

        // Resolved on first use so the app still starts without a key; only YouTube calls fail.
        private string ApiKey => _configuredApiKey ?? throw new YouTubeNotConfiguredException();

        // Ids, handles, and page tokens arrive from URLs and request parameters, so each is
        // escaped before it goes into a query string.
        private static string Escape(string value) => Uri.EscapeDataString(value);

        /// <summary>
        /// Playlist reads go out as the connected YouTube account when there is one, so private
        /// playlists are visible; otherwise they use the API key, which sees public and unlisted only.
        /// </summary>
        private async Task<(string Url, string? AccessToken)> AsOwnerWhenConnectedAsync(string url)
        {
            var accessToken = await _tokenProvider.GetAccessTokenAsync();
            return !string.IsNullOrEmpty(accessToken) ? (url, accessToken) : ($"{url}&key={ApiKey}", null);
        }

        /// <summary>
        /// Search for videos, channels, and playlists on YouTube
        /// </summary>
        public async Task<YouTubeSearchResultDto> SearchAsync(string query, string type = "video", int maxResults = 25, string? pageToken = null, string? channelId = null)
        {
            try
            {
                var url = $"search?part=snippet&q={Escape(query)}&type={Escape(type)}&maxResults={maxResults}&key={ApiKey}";

                if (!string.IsNullOrEmpty(pageToken))
                    url += $"&pageToken={Escape(pageToken)}";

                if (!string.IsNullOrEmpty(channelId))
                    url += $"&channelId={Escape(channelId)}";

                _logger.LogInformation("Searching YouTube with query: {Query}, type: {Type}, maxResults: {MaxResults}", query, type, maxResults);

                var jsonContent = await GetJsonAsync(url, $"search for '{query}'");
                var result = JsonSerializer.Deserialize<YouTubeSearchResultDto>(jsonContent, _jsonOptions);

                return result ?? new YouTubeSearchResultDto();
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error searching YouTube for query: {Query}", query);
                throw;
            }
        }

        /// <summary>
        /// Get detailed information about a specific video
        /// </summary>
        public async Task<YouTubeVideoDto?> GetVideoDetailsAsync(string videoId)
        {
            try
            {
                var url = $"videos?part=snippet,contentDetails,statistics,status&id={Escape(videoId)}&key={ApiKey}";

                _logger.LogInformation("Getting YouTube video details for ID: {VideoId}", videoId);

                var jsonContent = await GetJsonAsync(url, $"video details for {videoId}");
                var result = JsonSerializer.Deserialize<YouTubeVideoListResponseDto>(jsonContent, _jsonOptions);

                return result?.Items?.FirstOrDefault();
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube video details for ID: {VideoId}", videoId);
                throw;
            }
        }

        /// <summary>
        /// Get multiple videos by their IDs
        /// </summary>
        public async Task<List<YouTubeVideoDto>> GetVideosAsync(List<string> videoIds)
        {
            try
            {
                if (!videoIds.Any())
                    return new List<YouTubeVideoDto>();

                // The comma is the list separator YouTube expects, so each id is escaped on its own.
                var ids = string.Join(",", videoIds.Select(Escape));
                var url = $"videos?part=snippet,contentDetails,statistics,status&id={ids}&key={ApiKey}";

                _logger.LogInformation("Getting YouTube videos for {Count} IDs", videoIds.Count);

                var jsonContent = await GetJsonAsync(url, "video details batch");
                var result = JsonSerializer.Deserialize<YouTubeVideoListResponseDto>(jsonContent, _jsonOptions);

                return result?.Items ?? new List<YouTubeVideoDto>();
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube videos for IDs: {VideoIds}", string.Join(",", videoIds));
                throw;
            }
        }

        /// <summary>
        /// Get detailed information about a specific playlist
        /// </summary>
        public async Task<YouTubePlaylistDto?> GetPlaylistDetailsAsync(string playlistId)
        {
            try
            {
                var (url, accessToken) = await AsOwnerWhenConnectedAsync(
                    $"playlists?part=snippet,status,contentDetails&id={Escape(playlistId)}");

                _logger.LogInformation("Getting YouTube playlist details for ID: {PlaylistId}", playlistId);

                var jsonContent = await GetJsonAsync(url, $"playlist details for {playlistId}", accessToken);
                var result = JsonSerializer.Deserialize<YouTubePlaylistListResponseDto>(jsonContent, _jsonOptions);

                return result?.Items?.FirstOrDefault();
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube playlist details for ID: {PlaylistId}", playlistId);
                throw;
            }
        }

        /// <summary>
        /// Get a single page of playlist items along with its pagination token.
        /// Used by both the public single-page and full-pagination methods so each
        /// page is fetched exactly once (1 quota unit per page).
        /// </summary>
        private async Task<YouTubePlaylistItemListResponseDto> GetPlaylistItemsPageAsync(string playlistId, int maxResults, string? pageToken)
        {
            var url = $"playlistItems?part=snippet,contentDetails&playlistId={Escape(playlistId)}&maxResults={maxResults}";

            if (!string.IsNullOrEmpty(pageToken))
                url += $"&pageToken={Escape(pageToken)}";

            var (requestUrl, accessToken) = await AsOwnerWhenConnectedAsync(url);

            _logger.LogInformation("Getting YouTube playlist items for playlist ID: {PlaylistId}", playlistId);

            var jsonContent = await GetJsonAsync(requestUrl, $"playlist items for {playlistId}", accessToken);
            return JsonSerializer.Deserialize<YouTubePlaylistItemListResponseDto>(jsonContent, _jsonOptions)
                   ?? new YouTubePlaylistItemListResponseDto();
        }

        /// <summary>
        /// One page of a playlist's items. The page keeps its next-page token so a caller can
        /// ask for the following page; the items list is never null.
        /// </summary>
        public async Task<YouTubePlaylistItemListResponseDto> GetPlaylistItemsAsync(string playlistId, int maxResults = 50, string? pageToken = null)
        {
            try
            {
                var page = await GetPlaylistItemsPageAsync(playlistId, maxResults, pageToken);
                page.Items ??= new List<YouTubePlaylistItemDto>();
                return page;
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube playlist items for playlist ID: {PlaylistId}", playlistId);
                throw;
            }
        }

        /// <summary>
        /// Get all videos from a playlist (handles pagination)
        /// </summary>
        public async Task<List<YouTubePlaylistItemDto>> GetAllPlaylistItemsAsync(string playlistId)
        {
            var allItems = new List<YouTubePlaylistItemDto>();
            string? nextPageToken = null;

            try
            {
                do
                {
                    var page = await GetPlaylistItemsPageAsync(playlistId, 50, nextPageToken);
                    if (page.Items != null)
                        allItems.AddRange(page.Items);

                    nextPageToken = page.NextPageToken;

                } while (!string.IsNullOrEmpty(nextPageToken));

                return allItems;
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting all YouTube playlist items for playlist ID: {PlaylistId}", playlistId);
                throw;
            }
        }

        /// <summary>
        /// Every playlist the connected account owns, private and unlisted included (all pages,
        /// 1 quota unit per page of 50). Needs a connected account; the API key can't list them.
        /// </summary>
        public async Task<List<YouTubePlaylistDto>> GetMyPlaylistsAsync()
        {
            var accessToken = await _tokenProvider.GetAccessTokenAsync();
            if (string.IsNullOrEmpty(accessToken))
                throw new YouTubeNotConnectedException();
            var playlists = new List<YouTubePlaylistDto>();
            string? pageToken = null;

            try
            {
                do
                {
                    var url = "playlists?part=snippet,status,contentDetails&mine=true&maxResults=50";
                    if (!string.IsNullOrEmpty(pageToken))
                        url += $"&pageToken={Escape(pageToken)}";

                    var jsonContent = await GetJsonAsync(url, "the connected account's playlists", accessToken);
                    var page = JsonSerializer.Deserialize<YouTubePlaylistListResponseDto>(jsonContent, _jsonOptions);
                    if (page?.Items != null)
                        playlists.AddRange(page.Items);

                    pageToken = page?.NextPageToken;
                } while (!string.IsNullOrEmpty(pageToken));

                _logger.LogInformation("Listed {Count} playlists for the connected YouTube account", playlists.Count);
                return playlists;
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error listing the connected account's YouTube playlists");
                throw;
            }
        }

        /// <summary>
        /// Every channel the connected account subscribes to (all pages, 1 quota unit per page of
        /// 50, alphabetical). YouTube serves at most 1,000. Needs a connected account; the API
        /// key can't list them.
        /// </summary>
        public async Task<List<YouTubeSubscriptionDto>> GetMySubscriptionsAsync()
        {
            var accessToken = await _tokenProvider.GetAccessTokenAsync();
            if (string.IsNullOrEmpty(accessToken))
                throw new YouTubeNotConnectedException();
            var subscriptions = new List<YouTubeSubscriptionDto>();
            string? pageToken = null;

            try
            {
                do
                {
                    var url = "subscriptions?part=snippet&mine=true&maxResults=50&order=alphabetical";
                    if (!string.IsNullOrEmpty(pageToken))
                        url += $"&pageToken={Escape(pageToken)}";

                    var jsonContent = await GetJsonAsync(url, "the connected account's subscriptions", accessToken);
                    var page = JsonSerializer.Deserialize<YouTubeSubscriptionListResponseDto>(jsonContent, _jsonOptions);
                    if (page?.Items != null)
                        subscriptions.AddRange(page.Items);

                    pageToken = page?.NextPageToken;
                } while (!string.IsNullOrEmpty(pageToken));

                _logger.LogInformation("Listed {Count} subscriptions for the connected YouTube account", subscriptions.Count);
                return subscriptions;
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error listing the connected account's YouTube subscriptions");
                throw;
            }
        }

        /// <summary>
        /// Get detailed information about a specific channel
        /// </summary>
        public async Task<YouTubeChannelDto?> GetChannelDetailsAsync(string channelId)
        {
            try
            {
                var url = $"channels?part=snippet,contentDetails,statistics,brandingSettings&id={Escape(channelId)}&key={ApiKey}";

                _logger.LogInformation("Getting YouTube channel details for ID: {ChannelId}", channelId);

                var jsonContent = await GetJsonAsync(url, $"channel details for {channelId}");
                var result = JsonSerializer.Deserialize<YouTubeChannelListResponseDto>(jsonContent, _jsonOptions);

                return result?.Items?.FirstOrDefault();
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube channel details for ID: {ChannelId}", channelId);
                throw;
            }
        }

        /// <summary>
        /// Get channel details by username/handle
        /// </summary>
        public async Task<YouTubeChannelDto?> GetChannelByUsernameAsync(string username)
        {
            try
            {
                var url = $"channels?part=snippet,contentDetails,statistics,brandingSettings&forUsername={Escape(username)}&key={ApiKey}";

                _logger.LogInformation("Getting YouTube channel details for username: {Username}", username);

                var jsonContent = await GetJsonAsync(url, $"channel details for username {username}");
                var result = JsonSerializer.Deserialize<YouTubeChannelListResponseDto>(jsonContent, _jsonOptions);

                return result?.Items?.FirstOrDefault();
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube channel details for username: {Username}", username);
                throw;
            }
        }

        /// <summary>
        /// Get channel details by handle (e.g., @TheTaleFoundry)
        /// </summary>
        public async Task<YouTubeChannelDto?> GetChannelByHandleAsync(string handle)
        {
            try
            {
                // Ensure handle has @ prefix as required by the YouTube API
                var handleWithPrefix = handle.StartsWith("@") ? handle : $"@{handle}";
                var url = $"channels?part=snippet,contentDetails,statistics,brandingSettings&forHandle={Escape(handleWithPrefix)}&key={ApiKey}";

                _logger.LogInformation("Getting YouTube channel details for handle: {Handle}", handleWithPrefix);

                var jsonContent = await GetJsonAsync(url, $"channel details for handle {handleWithPrefix}");
                var result = JsonSerializer.Deserialize<YouTubeChannelListResponseDto>(jsonContent, _jsonOptions);

                return result?.Items?.FirstOrDefault();
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube channel details for handle: {Handle}", handle);
                throw;
            }
        }

        /// <summary>
        /// Get videos from a channel's uploads playlist
        /// </summary>
        public async Task<YouTubePlaylistItemListResponseDto> GetChannelUploadsAsync(string channelId, int maxResults = 25, string? pageToken = null)
        {
            try
            {
                // First get the channel to find the uploads playlist ID
                var channel = await GetChannelDetailsAsync(channelId);
                var uploadsPlaylistId = channel?.ContentDetails?.RelatedPlaylists?.Uploads;

                if (string.IsNullOrEmpty(uploadsPlaylistId))
                {
                    _logger.LogWarning("No uploads playlist found for channel ID: {ChannelId}", channelId);
                    return new YouTubePlaylistItemListResponseDto { Items = new List<YouTubePlaylistItemDto>() };
                }

                return await GetPlaylistItemsAsync(uploadsPlaylistId, maxResults, pageToken);
            }
            catch (Exception ex) when (ex is not YouTubeQuotaExceededException and not YouTubeNotConfiguredException)
            {
                _logger.LogError(ex, "Error getting YouTube channel uploads for channel ID: {ChannelId}", channelId);
                throw;
            }
        }

        /// <summary>
        /// Issue a GET and return the response body as a string. Transient failures
        /// (429 / 5xx) are retried with backoff by the resilience handler on the HttpClient
        /// (see <see cref="YouTubeResilience"/>); this method adds the one thing a status-code
        /// policy can't do: distinguishing a fatal daily-quota 403 from other errors by
        /// inspecting the response body, and surfacing it as a typed exception so a bulk
        /// import can stop cleanly and resume after the quota resets.
        /// </summary>
        private async Task<string> GetJsonAsync(string url, string operationDescription, string? accessToken = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (accessToken != null)
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            }

            using var response = await _httpClient.SendAsync(request);

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                var body = await response.Content.ReadAsStringAsync();
                var reason = ExtractYouTubeErrorReason(body);
                if (reason is "quotaExceeded" or "dailyLimitExceeded")
                {
                    _logger.LogError(
                        "YouTube API daily quota exhausted (reason: {Reason}) during {Operation}. " +
                        "Import should stop and resume after the quota resets.",
                        reason, operationDescription);
                    throw new YouTubeQuotaExceededException(
                        $"YouTube API daily quota exhausted (reason: {reason}) during {operationDescription}. " +
                        "Resume once the quota resets.",
                        reason);
                }
                // Some other 403 (e.g. forbidden resource) — fall through to the standard throw.
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }

        /// <summary>
        /// Extract the first error reason from a YouTube API error body
        /// (<c>error.errors[].reason</c>), or null if it can't be parsed.
        /// </summary>
        private static string? ExtractYouTubeErrorReason(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return null;

            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("error", out var error) &&
                    error.TryGetProperty("errors", out var errors) &&
                    errors.ValueKind == JsonValueKind.Array)
                {
                    foreach (var e in errors.EnumerateArray())
                    {
                        if (e.TryGetProperty("reason", out var reason) &&
                            reason.ValueKind == JsonValueKind.String)
                        {
                            return reason.GetString();
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // Non-JSON or unexpected shape — treat as "reason unknown".
            }

            return null;
        }
    }
}
