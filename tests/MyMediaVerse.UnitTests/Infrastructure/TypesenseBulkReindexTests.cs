using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Infrastructure.Models;
using MyMediaVerse.Infrastructure.Services.Search;
using MyMediaVerse.UnitTests.TestHelpers;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Typesense;

namespace MyMediaVerse.UnitTests.Infrastructure
{
    /// <summary>
    /// Covers the bulk media reindex: it sends the library in fixed-size chunks, and a run limited
    /// to one media type only indexes, lists and removes entries of that type.
    /// The Typesense client is substituted; the database is EF Core InMemory.
    /// </summary>
    [Trait("Category", "Unit")]
    public class TypesenseBulkReindexTests : InMemoryDbTestBase
    {
        private const string Collection = "media_items";

        private readonly ITypesenseClient _client = Substitute.For<ITypesenseClient>();
        private readonly TypesenseService _service;
        private readonly List<List<MediaItemDocument>> _importCalls = new();
        private readonly List<ExportParameters> _exportCalls = new();
        private List<TypesenseService.IdProjection> _indexed = new();
        private int? _failImportCall;

        public TypesenseBulkReindexTests()
        {
            var config = new ConfigurationBuilder().Build();
            _service = new TypesenseService(_client, Context, NullLogger<TypesenseService>.Instance, config);

            // The collection is reported missing, so the service creates it and moves on.
            _client.RetrieveCollection(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .ThrowsAsync(new TypesenseApiNotFoundException("collection not found"));

            _client.ImportDocuments(
                    Arg.Any<string>(), Arg.Any<IEnumerable<MediaItemDocument>>(), Arg.Any<int>(),
                    Arg.Any<ImportType>(), Arg.Any<int?>(), Arg.Any<bool?>())
                .Returns(call =>
                {
                    var documents = call.Arg<IEnumerable<MediaItemDocument>>().ToList();
                    _importCalls.Add(documents);
                    if (_failImportCall == _importCalls.Count)
                    {
                        throw new TaskCanceledException("request timed out");
                    }
                    return documents.Select(d => new ImportResponse(true, null!, null!, d.Id)).ToList();
                });

            _client.ExportDocuments<TypesenseService.IdProjection>(
                    Collection, Arg.Any<ExportParameters>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    _exportCalls.Add(call.Arg<ExportParameters>());
                    return _indexed;
                });
        }

        private async Task<List<Guid>> SeedAsync(MediaType type, int count)
        {
            var items = Enumerable.Range(0, count)
                .Select(i => type == MediaType.Movie
                    ? (BaseMediaItem)new Movie { Title = $"Movie {i}", MediaType = MediaType.Movie }
                    : new Website { Title = $"Website {i}", MediaType = MediaType.Website, Link = $"https://example.com/{i}" })
                .ToList();
            Context.AddRange(items);
            await Context.SaveChangesAsync();
            Context.ChangeTracker.Clear();
            return items.Select(i => i.Id).ToList();
        }

        private static List<TypesenseService.IdProjection> Indexed(IEnumerable<string> ids) =>
            ids.Select(id => new TypesenseService.IdProjection { Id = id }).ToList();

        [Fact]
        public async Task BulkReindex_SendsOneImportRequestPerChunk()
        {
            await SeedAsync(MediaType.Movie, 2500);

            var result = await _service.BulkReindexMediaItemsAsync();

            _importCalls.Select(c => c.Count).Should().Equal(1000, 1000, 500);
            result.Chunks.Should().Be(3);
            result.IndexedCount.Should().Be(2500);
            result.FailedCount.Should().Be(0);
            result.MediaType.Should().BeNull();
        }

        [Fact]
        public async Task BulkReindex_WithMediaType_IndexesOnlyThatType()
        {
            var movieIds = await SeedAsync(MediaType.Movie, 3);
            await SeedAsync(MediaType.Website, 2);

            var result = await _service.BulkReindexMediaItemsAsync("movie");

            result.MediaType.Should().Be("Movie");
            result.IndexedCount.Should().Be(3);
            _importCalls.Should().ContainSingle()
                .Which.Select(d => d.Id).Should().BeEquivalentTo(movieIds.Select(id => id.ToString()));
        }

        [Fact]
        public async Task BulkReindex_WithMediaType_ReconcilesOnlyEntriesOfThatType()
        {
            var movieIds = await SeedAsync(MediaType.Movie, 2);
            await SeedAsync(MediaType.Website, 2);
            // The filtered export only ever returns Movie entries; one of them no longer has a row.
            _indexed = Indexed(movieIds.Select(id => id.ToString()).Append("deleted-movie"));

            var result = await _service.BulkReindexMediaItemsAsync("Movie");

            _exportCalls.Should().ContainSingle().Which.FilterBy.Should().Be("media_type:=Movie");
            result.RemovedCount.Should().Be(1);
            await _client.Received(1).DeleteDocument<TypesenseService.IdProjection>(Collection, "deleted-movie");
            await _client.Received(1).DeleteDocument<TypesenseService.IdProjection>(Arg.Any<string>(), Arg.Any<string>());
        }

        [Fact]
        public async Task BulkReindex_WithoutMediaType_ReconcilesTheWholeCollection()
        {
            var movieIds = await SeedAsync(MediaType.Movie, 1);
            var websiteIds = await SeedAsync(MediaType.Website, 1);
            _indexed = Indexed(movieIds.Concat(websiteIds).Select(id => id.ToString()).Append("gone"));

            var result = await _service.BulkReindexMediaItemsAsync();

            _exportCalls.Should().ContainSingle().Which.FilterBy.Should().BeNull();
            result.RemovedCount.Should().Be(1);
            await _client.Received(1).DeleteDocument<TypesenseService.IdProjection>(Collection, "gone");
        }

        [Fact]
        public async Task BulkReindex_WhenAChunkFails_CarriesOn_AndSkipsReconcile()
        {
            await SeedAsync(MediaType.Movie, 2500);
            _failImportCall = 2;
            _indexed = Indexed(new[] { "would-be-orphan" });

            var result = await _service.BulkReindexMediaItemsAsync("Movie");

            _importCalls.Should().HaveCount(3);
            result.Chunks.Should().Be(3);
            result.FailedChunks.Should().Be(1);
            result.IndexedCount.Should().Be(1500);
            result.FailedCount.Should().Be(1000);
            result.RemovedCount.Should().Be(0);
            _exportCalls.Should().BeEmpty();
            await _client.DidNotReceive().DeleteDocument<TypesenseService.IdProjection>(Arg.Any<string>(), Arg.Any<string>());
        }

        [Fact]
        public async Task BulkReindexAllMediaItemsAsync_Throws_WhenAChunkFails()
        {
            await SeedAsync(MediaType.Movie, 1);
            _failImportCall = 1;

            var act = () => _service.BulkReindexAllMediaItemsAsync();

            await act.Should().ThrowAsync<InvalidOperationException>();
        }

        [Theory]
        [InlineData("Spaceship")]
        [InlineData("4")]
        [InlineData("999")]
        public async Task BulkReindex_WithUnknownMediaType_Throws_WithoutTouchingTheIndex(string mediaType)
        {
            var act = () => _service.BulkReindexMediaItemsAsync(mediaType);

            await act.Should().ThrowAsync<ArgumentException>();
            _client.ReceivedCalls().Should().BeEmpty();
        }
    }
}
