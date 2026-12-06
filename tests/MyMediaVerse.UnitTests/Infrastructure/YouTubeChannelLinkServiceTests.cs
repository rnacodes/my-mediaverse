using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Infrastructure.Services.Enrichment;
using MyMediaVerse.Shared.DTOs.YouTube;
using MyMediaVerse.Shared.Exceptions;
using MyMediaVerse.Shared.Interfaces;
using MyMediaVerse.UnitTests.TestData;
using MyMediaVerse.UnitTests.TestHelpers;

namespace MyMediaVerse.UnitTests.Infrastructure
{
    /// <summary>
    /// The channel-link run: filling the channel on videos that lack it, linking videos to
    /// stored channels in either import order, and what happens when YouTube no longer has a
    /// video, a request fails, or the daily quota runs out.
    /// </summary>
    [Trait("Category", "Unit")]
    public class YouTubeChannelLinkServiceTests : InMemoryDbTestBase
    {
        private readonly IYouTubeApiClient _mockYouTubeApiClient = Substitute.For<IYouTubeApiClient>();
        private readonly YouTubeChannelLinkService _service;

        public YouTubeChannelLinkServiceTests()
        {
            _service = new YouTubeChannelLinkService(
                Context, _mockYouTubeApiClient, NullLogger<YouTubeChannelLinkService>.Instance);

            // Unless a test says otherwise, every video id belongs to channel "UCowner".
            _mockYouTubeApiClient.GetVideosAsync(Arg.Any<List<string>>())
                .Returns(call => call.Arg<List<string>>().Select(id => VideoDto(id, "UCowner")).ToList());
        }

        private async Task<Video> AddVideoAsync(string externalId, string? channelExternalId = null, Guid? channelId = null, string platform = "YouTube")
        {
            var video = TestDataFactory.CreateVideo($"Video {externalId}");
            video.Platform = platform;
            video.ExternalId = externalId;
            video.ChannelExternalId = channelExternalId;
            video.ChannelId = channelId;
            Context.Videos.Add(video);
            await Context.SaveChangesAsync();
            return video;
        }

        private async Task<YouTubeChannel> AddChannelAsync(string externalId)
        {
            var channel = TestDataFactory.CreateYouTubeChannel($"Channel {externalId}", externalId);
            Context.YouTubeChannels.Add(channel);
            await Context.SaveChangesAsync();
            return channel;
        }

        private static YouTubeVideoDto VideoDto(string id, string channelId) => new()
        {
            Id = id,
            Snippet = new YouTubeVideoSnippetDto { Title = $"Video {id}", ChannelId = channelId, ChannelTitle = $"Name of {channelId}" }
        };

        private async Task<Video> ReloadAsync(Guid id)
        {
            Context.ChangeTracker.Clear();
            return (await Context.Videos.FindAsync(id))!;
        }

        [Fact]
        public async Task LinkChannels_FillsTheChannel_AndLinksWhenItIsStored()
        {
            var channel = await AddChannelAsync("UCowner");
            var video = await AddVideoAsync("vid1");

            var (result, changedIds) = await _service.LinkChannelsAsync();

            result.Success.Should().BeTrue();
            result.FilledCount.Should().Be(1);
            result.LinkedCount.Should().Be(1);
            result.RemainingCount.Should().Be(0);
            changedIds.Should().Equal(video.Id);
            var stored = await ReloadAsync(video.Id);
            stored.ChannelExternalId.Should().Be("UCowner");
            stored.ChannelTitle.Should().Be("Name of UCowner");
            stored.ChannelId.Should().Be(channel.Id);
        }

        [Fact]
        public async Task LinkChannels_FillsTheChannel_ButLinksNothing_WhenTheChannelIsNotStored()
        {
            var video = await AddVideoAsync("vid1");

            var (result, _) = await _service.LinkChannelsAsync();

            result.FilledCount.Should().Be(1);
            result.LinkedCount.Should().Be(0);
            var stored = await ReloadAsync(video.Id);
            stored.ChannelExternalId.Should().Be("UCowner");
            stored.ChannelId.Should().BeNull();
        }

        [Fact]
        public async Task LinkChannels_LinksVideosThatAlreadyKnowTheirChannel_WithoutCallingYouTube()
        {
            var channel = await AddChannelAsync("UCowner");
            var video = await AddVideoAsync("vid1", channelExternalId: "UCowner");
            var elsewhere = await AddVideoAsync("vid2", channelExternalId: "UCnotStored");

            var (result, changedIds) = await _service.LinkChannelsAsync();

            result.LinkedCount.Should().Be(1);
            changedIds.Should().Equal(video.Id);
            (await ReloadAsync(video.Id)).ChannelId.Should().Be(channel.Id);
            (await ReloadAsync(elsewhere.Id)).ChannelId.Should().BeNull();
            await _mockYouTubeApiClient.DidNotReceive().GetVideosAsync(Arg.Any<List<string>>());
        }

        [Fact]
        public async Task LinkChannels_NeverReplacesAnExistingLink()
        {
            await AddChannelAsync("UCowner");
            var other = await AddChannelAsync("UCother");
            var video = await AddVideoAsync("vid1", channelExternalId: "UCowner", channelId: other.Id);

            var (result, changedIds) = await _service.LinkChannelsAsync();

            result.LinkedCount.Should().Be(0);
            changedIds.Should().BeEmpty();
            (await ReloadAsync(video.Id)).ChannelId.Should().Be(other.Id);
        }

        [Fact]
        public async Task LinkChannels_LooksUpOnlyYouTubeVideosWithAnId()
        {
            await AddVideoAsync("vimeo1", platform: "Vimeo");
            var noId = TestDataFactory.CreateVideo("Added by hand");
            noId.ExternalId = null;
            Context.Videos.Add(noId);
            await Context.SaveChangesAsync();

            var (result, _) = await _service.LinkChannelsAsync();

            result.FilledCount.Should().Be(0);
            await _mockYouTubeApiClient.DidNotReceive().GetVideosAsync(Arg.Any<List<string>>());
        }

        [Fact]
        public async Task LinkChannels_ReportsAVideoYouTubeNoLongerHas_AndMovesItToTheBackOfTheQueue()
        {
            var gone = await AddVideoAsync("gone1");
            _mockYouTubeApiClient.GetVideosAsync(Arg.Any<List<string>>()).Returns(new List<YouTubeVideoDto>());

            var (result, _) = await _service.LinkChannelsAsync();

            result.NotFoundCount.Should().Be(1);
            result.RemainingCount.Should().Be(1);
            result.Warnings.Should().ContainSingle(w => w.Contains("gone1"));
            var stored = await ReloadAsync(gone.Id);
            stored.ChannelExternalId.Should().BeNull();
            stored.YouTubeRefreshedAt.Should().NotBeNull();
        }

        [Fact]
        public async Task LinkChannels_LooksUpAtMostTheLimit_InBatchesOf50()
        {
            for (var i = 0; i < 60; i++)
            {
                await AddVideoAsync($"vid{i:D3}");
            }

            var (result, _) = await _service.LinkChannelsAsync(limit: 55);

            result.FilledCount.Should().Be(55);
            result.RemainingCount.Should().Be(5);
            await _mockYouTubeApiClient.Received(2).GetVideosAsync(Arg.Any<List<string>>());
        }

        [Fact]
        public async Task LinkChannels_WhenTheQuotaRunsOut_StillLinksWhatItCan_AndSaysSo()
        {
            var channel = await AddChannelAsync("UCowner");
            var known = await AddVideoAsync("vid1", channelExternalId: "UCowner");
            await AddVideoAsync("vid2");
            _mockYouTubeApiClient.GetVideosAsync(Arg.Any<List<string>>())
                .ThrowsAsync(new YouTubeQuotaExceededException("quota used up", "quotaExceeded"));

            var (result, _) = await _service.LinkChannelsAsync();

            result.Success.Should().BeTrue();
            result.QuotaExceeded.Should().BeTrue();
            result.LinkedCount.Should().Be(1);
            result.RemainingCount.Should().Be(1);
            (await ReloadAsync(known.Id)).ChannelId.Should().Be(channel.Id);
        }

        [Fact]
        public async Task LinkChannels_WhenABatchFails_ReportsItAndKeepsGoing()
        {
            await AddVideoAsync("vid1");
            _mockYouTubeApiClient.GetVideosAsync(Arg.Any<List<string>>())
                .ThrowsAsync(new HttpRequestException("connection reset"));

            var (result, _) = await _service.LinkChannelsAsync();

            result.Success.Should().BeTrue();
            result.FailedCount.Should().Be(1);
            result.Errors.Should().ContainSingle(e => e.Contains("connection reset"));
            result.RemainingCount.Should().Be(1);
        }
    }
}
