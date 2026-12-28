using AwesomeAssertions;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Infrastructure.Services.Search;
using MyMediaVerse.UnitTests.TestData;

namespace MyMediaVerse.UnitTests.Infrastructure
{
    [Trait("Category", "Unit")]
    public class MixlistSearchTagsTests
    {
        private static Mixlist MixlistWith(string[] ownTopics, string[] ownGenres, params BaseMediaItem[] items)
        {
            var mixlist = new Mixlist { Name = "Tagged Mixlist" };
            foreach (var name in ownTopics) mixlist.Topics.Add(new Topic { Name = name });
            foreach (var name in ownGenres) mixlist.Genres.Add(new Genre { Name = name });
            foreach (var item in items) mixlist.MediaItems.Add(item);
            return mixlist;
        }

        private static Book BookWith(string[] topics, string[] genres)
        {
            var book = TestDataFactory.CreateBook("Tagged Book", "Author");
            foreach (var name in topics) book.Topics.Add(new Topic { Name = name });
            foreach (var name in genres) book.Genres.Add(new Genre { Name = name });
            return book;
        }

        [Fact]
        public void Topics_IncludeTheMixlistsOwnTopics_EvenWithNoMediaItems()
        {
            var mixlist = MixlistWith(new[] { "scp foundation" }, Array.Empty<string>());

            MixlistSearchTags.Topics(mixlist).Should().Equal("scp foundation");
        }

        [Fact]
        public void Genres_IncludeTheMixlistsOwnGenres_EvenWithNoMediaItems()
        {
            var mixlist = MixlistWith(Array.Empty<string>(), new[] { "horror" });

            MixlistSearchTags.Genres(mixlist).Should().Equal("horror");
        }

        [Fact]
        public void Topics_ListOwnTopicsFirst_ThenTheMediaItemsTopics_EachOnce()
        {
            var mixlist = MixlistWith(
                new[] { "writing", "history" },
                Array.Empty<string>(),
                BookWith(new[] { "history", "science" }, Array.Empty<string>()),
                BookWith(new[] { "Science", "art" }, Array.Empty<string>()));

            MixlistSearchTags.Topics(mixlist).Should().Equal("writing", "history", "science", "art");
        }

        [Fact]
        public void Genres_ListOwnGenresFirst_ThenTheMediaItemsGenres_EachOnce()
        {
            var mixlist = MixlistWith(
                Array.Empty<string>(),
                new[] { "essay" },
                BookWith(Array.Empty<string>(), new[] { "fantasy", "essay" }));

            MixlistSearchTags.Genres(mixlist).Should().Equal("essay", "fantasy");
        }

        [Fact]
        public void EmptyMixlist_HasNoTopicsOrGenres()
        {
            var mixlist = MixlistWith(Array.Empty<string>(), Array.Empty<string>());

            MixlistSearchTags.Topics(mixlist).Should().BeEmpty();
            MixlistSearchTags.Genres(mixlist).Should().BeEmpty();
        }
    }
}
