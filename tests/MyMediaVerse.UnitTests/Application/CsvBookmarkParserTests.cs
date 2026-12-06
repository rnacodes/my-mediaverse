using AwesomeAssertions;
using MyMediaVerse.Application.Services.Bookmarks;

namespace MyMediaVerse.UnitTests.Application
{
    /// <summary>
    /// Bookmark CSV exports as the services write them: columns found by header name, nested
    /// folders written as "Parent / Child", folder names that contain a bare slash, quoted
    /// multi-line excerpts, ISO and Unix dates, and rows that are not web links.
    /// </summary>
    [Trait("Category", "Unit")]
    public class CsvBookmarkParserTests
    {
        private readonly CsvBookmarkParser _parser = new();

        private static string Fixture(string name) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Bookmarks", name));

        [Fact]
        public void Parse_RaindropExport_ReadsEveryColumnItKnows()
        {
            var result = _parser.Parse(Fixture("raindrop-export.csv"));

            result.Bookmarks.Select(b => b.Url).Should().Equal(
                "https://example.com/palette",
                "https://example.com/skeptic",
                "https://example.com/compsci",
                "https://example.com/later",
                "https://example.com/quoted");
            result.NonWebLinkCount.Should().Be(2, "the empty link and the bookmarklet are not web links");

            var palette = result.Bookmarks[0];
            palette.Title.Should().Be("Palette tool");
            palette.FolderPath.Should().Equal("Design", "Color");
            palette.Tags.Should().Equal("color", "ui");
            palette.AddedAt.Should().Be(new DateTime(2024, 8, 30, 6, 40, 0, DateTimeKind.Utc));
            palette.Description.Should().Be("Pick colors that work together.\nSecond line of the excerpt, with a comma.");
            palette.Note.Should().BeNull();

            result.Bookmarks[1].Note.Should().Be("Read the intro first");
            result.Bookmarks[1].Description.Should().BeNull();
            result.Bookmarks[4].Title.Should().Be("Quoted, title");
            result.Bookmarks[4].Tags.Should().Equal("podcast");
            result.Bookmarks[4].AddedAt.Should().BeNull();
        }

        [Fact]
        public void Parse_SplitsFoldersOnSpacedSlashOnly_AndSkipsUnsorted()
        {
            var result = _parser.Parse(Fixture("raindrop-export.csv"));

            result.Bookmarks[1].FolderPath.Should().Equal(new[] { "Atheism/Skepticism" }, "a bare slash is part of the folder name");
            result.Bookmarks[2].FolderPath.Should().Equal("Programming and Web Development", "CompSci/Other Languages");
            result.Bookmarks[3].FolderPath.Should().BeEmpty("Raindrop's Unsorted collection is a catch-all, not a topic");
            result.Folders.Should().Equal(
                "Design/Color",
                "Atheism/Skepticism",
                "Programming and Web Development/CompSci/Other Languages");
        }

        [Fact]
        public void Parse_PocketExport_ReadsUnixDatesAndPipeSeparatedTags()
        {
            const string csv = """
                title,url,time_added,tags,status
                Long read,https://example.com/long,1700000000,reading|later,unread
                """;

            var bookmark = _parser.Parse(csv).Bookmarks.Single();

            bookmark.Title.Should().Be("Long read");
            bookmark.AddedAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1700000000).UtcDateTime);
            bookmark.Tags.Should().Equal("reading", "later");
            bookmark.FolderPath.Should().BeEmpty();
        }

        [Fact]
        public void Parse_InstapaperExport_MatchesHeadersCaseInsensitively()
        {
            const string csv = """
                URL,Title,Selection,Folder,Timestamp
                https://example.com/essay,An essay,A highlighted passage,Essays,1700000000
                """;

            var bookmark = _parser.Parse(csv).Bookmarks.Single();

            bookmark.Url.Should().Be("https://example.com/essay");
            bookmark.Title.Should().Be("An essay");
            bookmark.Description.Should().Be("A highlighted passage");
            bookmark.FolderPath.Should().Equal("Essays");
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("title,folder\nNo url column,Design")]
        public void Parse_EmptyContentOrNoUrlColumn_YieldsNothing(string content)
        {
            var result = _parser.Parse(content);

            result.Bookmarks.Should().BeEmpty();
            result.Folders.Should().BeEmpty();
        }

        [Theory]
        [InlineData("raindrop.csv", "id,title,note,excerpt,url,folder", true)]
        [InlineData("pocket.CSV", "title,url,time_added,tags,status", true)]
        [InlineData("export.txt", "﻿URL,Title,Selection,Folder,Timestamp", true)]
        [InlineData("goodreads.csv", "Book Id,Title,Author,ISBN", false)]
        [InlineData("bookmarks.html", "url,title", false)]
        [InlineData("bookmarks.csv", "", false)]
        public void CanParse_ClaimsOnlyFilesWhoseHeaderHasAUrlColumn(string fileName, string head, bool expected)
        {
            _parser.CanParse(fileName, head).Should().Be(expected);
        }

        [Theory]
        [InlineData("2024-08-30T06:40:00.000Z", 2024, 8, 30)]
        [InlineData("2024-08-30", 2024, 8, 30)]
        [InlineData("1700000000", 2023, 11, 14)]
        public void ParseDate_ReadsIsoAndUnixValues(string raw, int year, int month, int day)
        {
            CsvBookmarkParser.ParseDate(raw)!.Value.Date.Should().Be(new DateTime(year, month, day));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("yesterday-ish")]
        [InlineData("1900-01-01T00:00:00Z")]
        public void ParseDate_DropsMissingOrImplausibleValues(string? raw)
        {
            CsvBookmarkParser.ParseDate(raw).Should().BeNull();
        }
    }
}
