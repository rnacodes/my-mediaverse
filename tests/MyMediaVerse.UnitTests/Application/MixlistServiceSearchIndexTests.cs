using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MyMediaVerse.Application.Services;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.DTOs;
using MyMediaVerse.Shared.Interfaces;
using MyMediaVerse.UnitTests.TestData;
using MyMediaVerse.UnitTests.TestHelpers;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MyMediaVerse.UnitTests.Application
{
    /// <summary>
    /// A mixlist's search document follows every change to the mixlist, and a search
    /// failure never undoes or fails the change itself.
    /// </summary>
    [Trait("Category", "Unit")]
    public class MixlistServiceSearchIndexTests : InMemoryDbTestBase
    {
        private readonly ITypesenseService _typesense = Substitute.For<ITypesenseService>();
        private readonly IThumbnailStorageService _thumbnails = Substitute.For<IThumbnailStorageService>();
        private readonly MixlistService _service;

        public MixlistServiceSearchIndexTests()
        {
            _service = new MixlistService(Context, _thumbnails, _typesense, NullLogger<MixlistService>.Instance);
        }

        private async Task<Mixlist> SeedMixlistAsync(params BaseMediaItem[] items)
        {
            var mixlist = new Mixlist { Name = "Seeded Mixlist" };
            foreach (var item in items)
            {
                mixlist.MediaItems.Add(item);
            }

            Context.Add(mixlist);
            await Context.SaveChangesAsync();
            return mixlist;
        }

        [Fact]
        public async Task CreateMixlist_IndexesTheNewMixlist()
        {
            var created = await _service.CreateMixlistAsync(new CreateMixlistDto { Name = "Weekend Reads" });

            await _typesense.Received(1).ReindexMixlistByIdAsync(created.Id);
        }

        [Fact]
        public async Task UpdateMixlist_ReindexesTheMixlist()
        {
            var mixlist = await SeedMixlistAsync();

            await _service.UpdateMixlistAsync(mixlist.Id, new UpdateMixlistDto { Name = "Renamed" });

            await _typesense.Received(1).ReindexMixlistByIdAsync(mixlist.Id);
        }

        [Fact]
        public async Task UpdateMixlist_WhenTheMixlistDoesNotExist_DoesNotTouchTheIndex()
        {
            var result = await _service.UpdateMixlistAsync(Guid.NewGuid(), new UpdateMixlistDto { Name = "Renamed" });

            result.Should().BeNull();
            await _typesense.DidNotReceiveWithAnyArgs().ReindexMixlistByIdAsync(default);
        }

        [Fact]
        public async Task AddMediaItem_ReindexesTheMixlist()
        {
            var mixlist = await SeedMixlistAsync();
            var book = TestDataFactory.CreateBook("Added Book", "Author");
            Context.Add(book);
            await Context.SaveChangesAsync();

            await _service.AddMediaItemToMixlistAsync(mixlist.Id, book.Id);

            await _typesense.Received(1).ReindexMixlistByIdAsync(mixlist.Id);
        }

        [Fact]
        public async Task AddMediaItem_WhenAlreadyInTheMixlist_DoesNotReindex()
        {
            var book = TestDataFactory.CreateBook("Already There", "Author");
            var mixlist = await SeedMixlistAsync(book);

            var result = await _service.AddMediaItemToMixlistAsync(mixlist.Id, book.Id);

            result.AlreadyInMixlist.Should().BeTrue();
            await _typesense.DidNotReceiveWithAnyArgs().ReindexMixlistByIdAsync(default);
        }

        [Fact]
        public async Task RemoveMediaItem_ReindexesTheMixlist()
        {
            var book = TestDataFactory.CreateBook("Leaving Book", "Author");
            var mixlist = await SeedMixlistAsync(book);

            await _service.RemoveMediaItemFromMixlistAsync(mixlist.Id, book.Id);

            await _typesense.Received(1).ReindexMixlistByIdAsync(mixlist.Id);
        }

        [Fact]
        public async Task DeleteMixlist_RemovesItFromTheIndex()
        {
            var mixlist = await SeedMixlistAsync();

            var deleted = await _service.DeleteMixlistAsync(mixlist.Id);

            deleted.Should().BeTrue();
            await _typesense.Received(1).DeleteMixlistAsync(mixlist.Id);
            await _typesense.DidNotReceiveWithAnyArgs().ReindexMixlistByIdAsync(default);
        }

        [Fact]
        public async Task ImportMixlists_IndexesEachImportedMixlist()
        {
            var result = await _service.ImportMixlistsAsync(new List<ImportMixlistDto>
            {
                new() { Name = "Imported One" },
                new() { Name = "Imported Two" }
            });

            result.ImportedMixlists.Should().HaveCount(2);
            await _typesense.ReceivedWithAnyArgs(2).ReindexMixlistByIdAsync(default);
        }

        [Fact]
        public async Task CreateMixlist_WhenSearchFails_StillSavesAndReturnsTheMixlist()
        {
            _typesense.ReindexMixlistByIdAsync(Arg.Any<Guid>()).ThrowsAsync(new HttpRequestException("search is down"));

            var created = await _service.CreateMixlistAsync(new CreateMixlistDto { Name = "Saved Anyway" });

            created.Name.Should().Be("Saved Anyway");
            Context.Mixlists.Should().ContainSingle(m => m.Id == created.Id);
        }

        [Fact]
        public async Task DeleteMixlist_WhenSearchFails_StillDeletesTheMixlist()
        {
            var mixlist = await SeedMixlistAsync();
            _typesense.DeleteMixlistAsync(Arg.Any<Guid>()).ThrowsAsync(new HttpRequestException("search is down"));

            var deleted = await _service.DeleteMixlistAsync(mixlist.Id);

            deleted.Should().BeTrue();
            Context.Mixlists.Should().BeEmpty();
        }
    }
}
