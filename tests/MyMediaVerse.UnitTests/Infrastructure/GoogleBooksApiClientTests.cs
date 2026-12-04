using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using MyMediaVerse.Infrastructure.Clients.Google;
using MyMediaVerse.Shared.DTOs.GoogleBooks;
using MyMediaVerse.Shared.Exceptions;
using MyMediaVerse.Shared.Interfaces;
using MyMediaVerse.UnitTests.TestHelpers;
using Xunit;

namespace MyMediaVerse.UnitTests.Infrastructure
{
    [Trait("Category", "Unit")]
    public class GoogleBooksApiClientTests
    {
        private readonly ILogger<GoogleBooksApiClient> _mockLogger;
        private readonly IConfiguration _mockConfiguration;
        private readonly TestHttpMessageHandler _mockHttpMessageHandler;
        private readonly HttpClient _httpClient;
        private readonly IGoogleBooksApiClient _googleBooksApiClient;

        public GoogleBooksApiClientTests()
        {
            _mockLogger = Substitute.For<ILogger<GoogleBooksApiClient>>();
            _mockConfiguration = Substitute.For<IConfiguration>();
            _mockHttpMessageHandler = new TestHttpMessageHandler();

            // Setup configuration to return a test API key
            _mockConfiguration["GoogleBooks:ApiKey"].Returns("test-api-key");

            _httpClient = new HttpClient(_mockHttpMessageHandler)
            {
                BaseAddress = new Uri("https://www.googleapis.com/books/v1/")
            };

            _googleBooksApiClient = new GoogleBooksApiClient(_httpClient, _mockLogger, _mockConfiguration);
        }

        [Fact]
        public async Task SearchBooksAsync_WithValidQuery_ReturnsSearchResult()
        {
            // Arrange
            var query = "test book";
            var expectedResponse = new GoogleBooksSearchResultDto
            {
                TotalItems = 1,
                Items = new[]
                {
                    new GoogleBooksVolumeDto
                    {
                        Id = "abc123",
                        VolumeInfo = new GoogleBooksVolumeInfoDto
                        {
                            Title = "Test Book",
                            Authors = new[] { "Test Author" },
                            PublishedDate = "2020"
                        }
                    }
                }
            };

            SetupMockHttpResponse(expectedResponse);

            // Act
            var result = await _googleBooksApiClient.SearchBooksAsync(query);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result.TotalItems);
            Assert.Single(result.Items!);
            Assert.Equal("Test Book", result.Items![0].VolumeInfo?.Title);
            Assert.Equal("Test Author", result.Items[0].VolumeInfo?.Authors?[0]);
        }

        [Fact]
        public async Task SearchBooksByTitleAsync_WithValidTitle_ReturnsSearchResult()
        {
            // Arrange
            var title = "Test Book";
            var expectedResponse = new GoogleBooksSearchResultDto
            {
                TotalItems = 1,
                Items = new[]
                {
                    new GoogleBooksVolumeDto
                    {
                        Id = "abc123",
                        VolumeInfo = new GoogleBooksVolumeInfoDto
                        {
                            Title = title,
                            Authors = new[] { "Test Author" }
                        }
                    }
                }
            };

            SetupMockHttpResponse(expectedResponse);

            // Act
            var result = await _googleBooksApiClient.SearchBooksByTitleAsync(title);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result.TotalItems);
            Assert.Single(result.Items!);
            Assert.Equal(title, result.Items![0].VolumeInfo?.Title);
        }

        [Fact]
        public async Task SearchBooksByAuthorAsync_WithValidAuthor_ReturnsSearchResult()
        {
            // Arrange
            var author = "Test Author";
            var expectedResponse = new GoogleBooksSearchResultDto
            {
                TotalItems = 1,
                Items = new[]
                {
                    new GoogleBooksVolumeDto
                    {
                        Id = "abc123",
                        VolumeInfo = new GoogleBooksVolumeInfoDto
                        {
                            Title = "Test Book",
                            Authors = new[] { author }
                        }
                    }
                }
            };

            SetupMockHttpResponse(expectedResponse);

            // Act
            var result = await _googleBooksApiClient.SearchBooksByAuthorAsync(author);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result.TotalItems);
            Assert.Single(result.Items!);
            Assert.Equal(author, result.Items![0].VolumeInfo?.Authors?[0]);
        }

        [Fact]
        public async Task SearchBooksByISBNAsync_WithValidISBN_ReturnsSearchResult()
        {
            // Arrange
            var isbn = "9780123456789";
            var expectedResponse = new GoogleBooksSearchResultDto
            {
                TotalItems = 1,
                Items = new[]
                {
                    new GoogleBooksVolumeDto
                    {
                        Id = "abc123",
                        VolumeInfo = new GoogleBooksVolumeInfoDto
                        {
                            Title = "Test Book",
                            IndustryIdentifiers = new[]
                            {
                                new GoogleBooksIndustryIdentifierDto
                                {
                                    Type = "ISBN_13",
                                    Identifier = isbn
                                }
                            }
                        }
                    }
                }
            };

            SetupMockHttpResponse(expectedResponse);

            // Act
            var result = await _googleBooksApiClient.SearchBooksByISBNAsync(isbn);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result.TotalItems);
            Assert.Single(result.Items!);
            Assert.Equal(isbn, result.Items![0].VolumeInfo?.IndustryIdentifiers?[0].Identifier);
        }

        [Fact]
        public async Task GetVolumeByIdAsync_WithValidId_ReturnsVolumeDto()
        {
            // Arrange
            var volumeId = "abc123";
            var expectedResponse = new GoogleBooksVolumeDto
            {
                Id = volumeId,
                VolumeInfo = new GoogleBooksVolumeInfoDto
                {
                    Title = "Test Book",
                    Authors = new[] { "Test Author" },
                    Description = "A test book description",
                    Publisher = "Test Publisher",
                    PublishedDate = "2020-01-01"
                }
            };

            SetupMockHttpResponse(expectedResponse);

            // Act
            var result = await _googleBooksApiClient.GetVolumeByIdAsync(volumeId);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(volumeId, result.Id);
            Assert.Equal("Test Book", result.VolumeInfo?.Title);
            Assert.Equal("A test book description", result.VolumeInfo?.Description);
        }

        [Fact]
        public async Task SearchBooksAsync_WithPaginationParameters_IncludesInRequest()
        {
            // Arrange
            var query = "test";
            var startIndex = 10;
            var maxResults = 20;
            var expectedResponse = new GoogleBooksSearchResultDto
            {
                TotalItems = 100,
                Items = new[] { new GoogleBooksVolumeDto { Id = "abc123" } }
            };

            SetupMockHttpResponse(expectedResponse);

            // Act
            var result = await _googleBooksApiClient.SearchBooksAsync(query, startIndex, maxResults);

            // Assert
            Assert.NotNull(result);
            _mockHttpMessageHandler.Requests.Should().ContainSingle(req =>
                req.RequestUri!.ToString().Contains($"startIndex={startIndex}") &&
                req.RequestUri.ToString().Contains($"maxResults={maxResults}"));
        }

        [Fact]
        public async Task SearchBooksAsync_WithHttpError_ThrowsException()
        {
            // Arrange
            var query = "test book";

            _mockHttpMessageHandler.RespondWith(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.InternalServerError,
                Content = new StringContent("Internal Server Error")
            });

            // Act & Assert
            await Assert.ThrowsAsync<HttpRequestException>(() => _googleBooksApiClient.SearchBooksAsync(query));
        }

        private const string DailyQuotaBody = """
            {"error":{"code":429,"message":"Quota exceeded for quota metric 'Queries' and limit 'Queries per day'.",
              "details":[{"metadata":{"quota_unit":"1/d/{project}","quota_limit":"defaultPerDayPerProject"}}]}}
            """;

        private const string PerMinuteQuotaBody = """
            {"error":{"code":429,"message":"Quota exceeded for quota metric 'Queries' and limit 'Queries per minute'.",
              "details":[{"metadata":{"quota_unit":"1/min/{project}","quota_limit":"defaultPerMinutePerProject"}}]}}
            """;

        private bool LoggedAtLevel(LogLevel level) =>
            _mockLogger.ReceivedCalls().Any(call =>
                call.GetMethodInfo().Name == nameof(ILogger.Log)
                && call.GetArguments()[0] is LogLevel logged
                && logged == level);

        [Fact]
        public async Task SearchBooksAsync_WhenDailyLimitReached_ThrowsDailyLimitAndLogsNoError()
        {
            _mockHttpMessageHandler.RespondWith(HttpStatusCode.TooManyRequests, DailyQuotaBody);

            await Assert.ThrowsAsync<GoogleBooksDailyLimitException>(() => _googleBooksApiClient.SearchBooksAsync("test book"));

            // Errors go to Sentry; the expected daily limit must not.
            LoggedAtLevel(LogLevel.Error).Should().BeFalse();
            LoggedAtLevel(LogLevel.Warning).Should().BeTrue();
        }

        [Fact]
        public async Task GetVolumeByIdAsync_WhenDailyLimitReached_ThrowsDailyLimitAndLogsNoError()
        {
            _mockHttpMessageHandler.RespondWith(HttpStatusCode.TooManyRequests, DailyQuotaBody);

            await Assert.ThrowsAsync<GoogleBooksDailyLimitException>(() => _googleBooksApiClient.GetVolumeByIdAsync("abc123"));

            LoggedAtLevel(LogLevel.Error).Should().BeFalse();
        }

        [Fact]
        public async Task SearchBooksAsync_WhenPerMinuteLimitReached_KeepsTheOrdinaryErrorPath()
        {
            _mockHttpMessageHandler.RespondWith(HttpStatusCode.TooManyRequests, PerMinuteQuotaBody);

            var ex = await Assert.ThrowsAsync<HttpRequestException>(() => _googleBooksApiClient.SearchBooksAsync("test book"));

            ex.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            LoggedAtLevel(LogLevel.Error).Should().BeTrue();
        }

        [Fact]
        public async Task GetVolumeByIdAsync_WithNotFound_ReturnsNull()
        {
            // Arrange
            var volumeId = "invalid-id";

            _mockHttpMessageHandler.RespondWith(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.NotFound,
                Content = new StringContent("Not Found")
            });

            // Act
            var result = await _googleBooksApiClient.GetVolumeByIdAsync(volumeId);

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public async Task SearchBooksAsync_WithoutApiKey_ThrowsNotConfiguredWithoutCallingGoogle()
        {
            await WithoutApiKeyAsync(async client =>
            {
                await Assert.ThrowsAsync<GoogleBooksNotConfiguredException>(() => client.SearchBooksAsync("test book"));
            });

            _mockHttpMessageHandler.Requests.Should().BeEmpty();
        }

        [Fact]
        public async Task GetVolumeByIdAsync_WithoutApiKey_ThrowsNotConfiguredWithoutCallingGoogle()
        {
            await WithoutApiKeyAsync(async client =>
            {
                await Assert.ThrowsAsync<GoogleBooksNotConfiguredException>(() => client.GetVolumeByIdAsync("abc123"));
            });

            _mockHttpMessageHandler.Requests.Should().BeEmpty();
        }

        [Fact]
        public async Task SearchBooksAsync_WithApiKey_SendsKeyInRequest()
        {
            SetupMockHttpResponse(new GoogleBooksSearchResultDto { TotalItems = 0 });

            await _googleBooksApiClient.SearchBooksAsync("test book");

            _mockHttpMessageHandler.Requests.Should().ContainSingle(req =>
                req.RequestUri!.ToString().Contains("key=test-api-key"));
        }

        // The client prefers the environment variable over configuration, so it is cleared for
        // the duration of the call to keep the test independent of the machine it runs on.
        private async Task WithoutApiKeyAsync(Func<IGoogleBooksApiClient, Task> act)
        {
            const string variableName = "GOOGLE_BOOKS_API_KEY";
            var original = Environment.GetEnvironmentVariable(variableName);
            Environment.SetEnvironmentVariable(variableName, null);

            try
            {
                var configuration = Substitute.For<IConfiguration>();
                configuration["GoogleBooks:ApiKey"].Returns((string?)null);

                var client = new GoogleBooksApiClient(_httpClient, _mockLogger, configuration);
                await act(client);
            }
            finally
            {
                Environment.SetEnvironmentVariable(variableName, original);
            }
        }

        private void SetupMockHttpResponse<T>(T responseObject)
        {
            var jsonResponse = JsonSerializer.Serialize(responseObject, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

            _mockHttpMessageHandler.RespondWith(HttpStatusCode.OK, jsonResponse);
        }
    }
}
