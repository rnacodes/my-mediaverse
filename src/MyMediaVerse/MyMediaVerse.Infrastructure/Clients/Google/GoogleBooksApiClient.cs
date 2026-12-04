using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyMediaVerse.Shared.DTOs.GoogleBooks;
using MyMediaVerse.Shared.Exceptions;
using MyMediaVerse.Shared.Interfaces;

namespace MyMediaVerse.Infrastructure.Clients.Google
{
    /// <summary>
    /// Client for Google Books API.
    /// Requires GOOGLE_BOOKS_API_KEY environment variable or GoogleBooks:ApiKey configuration;
    /// without a key every call throws <see cref="GoogleBooksNotConfiguredException"/>.
    /// </summary>
    public class GoogleBooksApiClient : IGoogleBooksApiClient
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<GoogleBooksApiClient> _logger;
        private readonly string? _apiKey;
        private readonly JsonSerializerOptions _jsonOptions;

        public GoogleBooksApiClient(
            HttpClient httpClient,
            ILogger<GoogleBooksApiClient> logger,
            IConfiguration configuration)
        {
            _httpClient = httpClient;
            _logger = logger;
            _apiKey = Environment.GetEnvironmentVariable("GOOGLE_BOOKS_API_KEY")
                      ?? configuration["GoogleBooks:ApiKey"];

            if (string.IsNullOrEmpty(_apiKey))
            {
                _logger.LogWarning("Google Books API key not configured. Set GOOGLE_BOOKS_API_KEY environment variable or GoogleBooks:ApiKey in configuration.");
            }

            _jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            };
        }

        public async Task<GoogleBooksSearchResultDto> SearchBooksAsync(string query, int? startIndex = null, int? maxResults = null)
        {
            EnsureConfigured();

            try
            {
                var queryParams = new List<string>
                {
                    $"q={Uri.EscapeDataString(query)}"
                };

                if (startIndex.HasValue) queryParams.Add($"startIndex={startIndex}");
                if (maxResults.HasValue) queryParams.Add($"maxResults={Math.Min(maxResults.Value, 40)}"); // Max 40 per request
                queryParams.Add($"key={_apiKey}");

                var queryString = string.Join("&", queryParams);
                var fullUrl = $"volumes?{queryString}";

                _logger.LogInformation("Searching Google Books with query: {Query}, startIndex: {StartIndex}, maxResults: {MaxResults}",
                    query, startIndex, maxResults);

                var response = await _httpClient.GetAsync(fullUrl);
                await ThrowIfDailyLimitReachedAsync(response);
                response.EnsureSuccessStatusCode();

                var jsonContent = await response.Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<GoogleBooksSearchResultDto>(jsonContent, _jsonOptions);

                return result ?? new GoogleBooksSearchResultDto();
            }
            catch (GoogleBooksDailyLimitException)
            {
                // Expected once a day on big runs; logged as a warning, so it stays out of Sentry.
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error searching Google Books for query: {Query}", query);
                throw;
            }
        }

        public async Task<GoogleBooksSearchResultDto> SearchBooksByTitleAsync(string title, int? startIndex = null, int? maxResults = null)
        {
            var query = $"intitle:{title}";
            return await SearchBooksAsync(query, startIndex, maxResults);
        }

        public async Task<GoogleBooksSearchResultDto> SearchBooksByAuthorAsync(string author, int? startIndex = null, int? maxResults = null)
        {
            var query = $"inauthor:{author}";
            return await SearchBooksAsync(query, startIndex, maxResults);
        }

        public async Task<GoogleBooksSearchResultDto> SearchBooksByISBNAsync(string isbn)
        {
            // Clean ISBN - remove dashes and spaces
            var cleanIsbn = isbn.Replace("-", "").Replace(" ", "").Trim();
            var query = $"isbn:{cleanIsbn}";
            return await SearchBooksAsync(query, maxResults: 1);
        }

        public async Task<GoogleBooksVolumeDto?> GetVolumeByIdAsync(string volumeId)
        {
            EnsureConfigured();

            try
            {
                _logger.LogInformation("Getting Google Books volume details for ID: {VolumeId}", volumeId);

                var url = $"volumes/{volumeId}?key={_apiKey}";

                var response = await _httpClient.GetAsync(url);

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    _logger.LogWarning("Volume not found for ID: {VolumeId}", volumeId);
                    return null;
                }

                await ThrowIfDailyLimitReachedAsync(response);
                response.EnsureSuccessStatusCode();

                var jsonContent = await response.Content.ReadAsStringAsync();
                return JsonSerializer.Deserialize<GoogleBooksVolumeDto>(jsonContent, _jsonOptions);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Volume not found for ID: {VolumeId}", volumeId);
                return null;
            }
            catch (GoogleBooksDailyLimitException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting Google Books volume for ID: {VolumeId}", volumeId);
                throw;
            }
        }

        /// <summary>
        /// Turns Google's "daily quota used up" 429 into <see cref="GoogleBooksDailyLimitException"/>
        /// so batch callers can stop. Other 429s keep the ordinary error path.
        /// </summary>
        private async Task ThrowIfDailyLimitReachedAsync(HttpResponseMessage response)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests
                && await GoogleBooksResilience.IsDailyQuotaExhaustedAsync(response, CancellationToken.None))
            {
                _logger.LogWarning("Google Books daily limit reached");
                throw new GoogleBooksDailyLimitException();
            }
        }

        private void EnsureConfigured()
        {
            if (string.IsNullOrEmpty(_apiKey))
            {
                throw new GoogleBooksNotConfiguredException();
            }
        }
    }
}
