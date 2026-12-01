using System.Text.Json;
using AwesomeAssertions;
using MyMediaVerse.Shared.DTOs.Readwise;

namespace MyMediaVerse.UnitTests.Shared
{
    /// <summary>
    /// Readwise's export endpoint sends nextPageCursor as a number; the DTO keeps it as text.
    /// Uses the same options as ReadwiseApiClient.GetExportAsync.
    /// </summary>
    [Trait("Category", "Unit")]
    public class ReadwiseExportResponseTests
    {
        private static readonly JsonSerializerOptions ClientOptions = new() { PropertyNameCaseInsensitive = true };

        [Theory]
        [InlineData("{\"count\":2,\"nextPageCursor\":48213301,\"results\":[]}", "48213301")]
        [InlineData("{\"count\":2,\"nextPageCursor\":\"48213301\",\"results\":[]}", "48213301")]
        [InlineData("{\"count\":2,\"nextPageCursor\":null,\"results\":[]}", null)]
        [InlineData("{\"count\":2,\"results\":[]}", null)]
        public void NextPageCursor_ReadsNumberStringOrNull(string json, string? expected)
        {
            var response = JsonSerializer.Deserialize<ReadwiseExportResponse>(json, ClientOptions);

            response!.nextPageCursor.Should().Be(expected);
        }
    }
}
