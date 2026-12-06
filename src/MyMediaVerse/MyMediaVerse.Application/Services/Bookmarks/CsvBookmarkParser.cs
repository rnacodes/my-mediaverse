using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using MyMediaVerse.Shared.Interfaces;

namespace MyMediaVerse.Application.Services.Bookmarks
{
    /// <summary>
    /// Reads a bookmark CSV export. Columns are found by header name, not position, so one parser
    /// covers the common services: Raindrop (<c>url,title,note,excerpt,folder,tags,created</c>),
    /// Pocket (<c>title,url,time_added,tags</c>) and Instapaper (<c>URL,Title,Selection,Folder,Timestamp</c>).
    /// Only a URL column is required.
    /// </summary>
    public sealed class CsvBookmarkParser : IBookmarkFileParser
    {
        private static readonly string[] UrlColumns = { "url", "link", "href" };
        private static readonly string[] TitleColumns = { "title", "name" };
        private static readonly string[] FolderColumns = { "folder", "collection" };
        private static readonly string[] TagColumns = { "tags" };
        private static readonly string[] DateColumns = { "created", "time_added", "timestamp", "date_added" };
        private static readonly string[] DescriptionColumns = { "excerpt", "description", "selection" };
        private static readonly string[] NoteColumns = { "note", "notes" };

        // Raindrop writes a nested folder as "Parent / Child". A bare "/" stays part of the name,
        // so a folder called "Atheism/Skepticism" remains one topic, as it does in the HTML import.
        private const string FolderSeparator = " / ";

        private static readonly char[] TagSeparators = { ',', '|', ';' };

        public bool CanParse(string fileName, string head)
        {
            var extension = Path.GetExtension(fileName ?? string.Empty);
            if (extension.Equals(".html", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".htm", StringComparison.OrdinalIgnoreCase))
                return false;

            if (string.IsNullOrWhiteSpace(head))
                return false;

            // Claim the file only when its header names a URL column; anything else gets the
            // endpoint's "not a bookmark export" answer instead of an empty preview.
            var firstLine = head.TrimStart('﻿').Split('\n')[0].TrimEnd('\r');
            try
            {
                using var reader = new StringReader(firstLine);
                using var csv = new CsvReader(reader, CreateConfiguration());
                if (!csv.Read()) return false;
                csv.ReadHeader();
                return FindColumn(csv.HeaderRecord, UrlColumns) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public BookmarkParseResult Parse(string content)
        {
            var bookmarks = new List<ParsedBookmark>();
            var folders = new List<string>();
            var seenFolders = new HashSet<string>(StringComparer.Ordinal);
            var nonWebLinks = 0;

            if (string.IsNullOrWhiteSpace(content))
                return new BookmarkParseResult(bookmarks, 0, folders);

            using var reader = new StringReader(content.TrimStart('﻿'));
            using var csv = new CsvReader(reader, CreateConfiguration());

            if (!csv.Read())
                return new BookmarkParseResult(bookmarks, 0, folders);
            csv.ReadHeader();

            var header = csv.HeaderRecord;
            var urlIndex = FindColumn(header, UrlColumns);
            if (urlIndex < 0)
                return new BookmarkParseResult(bookmarks, 0, folders);

            var titleIndex = FindColumn(header, TitleColumns);
            var folderIndex = FindColumn(header, FolderColumns);
            var tagIndex = FindColumn(header, TagColumns);
            var dateIndex = FindColumn(header, DateColumns);
            var descriptionIndex = FindColumn(header, DescriptionColumns);
            var noteIndex = FindColumn(header, NoteColumns);

            while (csv.Read())
            {
                var url = Field(csv, urlIndex);
                if (url == null || !IsWebLink(url))
                {
                    nonWebLinks++;
                    continue;
                }

                var path = ParseFolderPath(Field(csv, folderIndex));
                if (path.Count > 0)
                {
                    var joined = string.Join("/", path);
                    if (seenFolders.Add(joined)) folders.Add(joined);
                }

                bookmarks.Add(new ParsedBookmark(
                    url,
                    Field(csv, titleIndex),
                    ParseDate(Field(csv, dateIndex)),
                    path,
                    ParseTags(Field(csv, tagIndex)),
                    Field(csv, descriptionIndex),
                    Field(csv, noteIndex)));
            }

            return new BookmarkParseResult(bookmarks, nonWebLinks, folders);
        }

        /// <summary>
        /// ISO 8601 (Raindrop) or a Unix timestamp (Pocket, Instapaper). Anything implausible is dropped.
        /// </summary>
        public static DateTime? ParseDate(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            var value = raw.Trim();
            if (value.All(char.IsDigit))
                return NetscapeBookmarkParser.ParseAddDate(value);

            if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
                return null;

            var date = parsed.UtcDateTime;
            return date.Year < 1990 || date > DateTime.UtcNow.AddDays(1) ? null : date;
        }

        private static IReadOnlyList<string> ParseFolderPath(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return Array.Empty<string>();

            var segments = raw
                .Split(FolderSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => s.Length > 0)
                .ToList();

            if (segments.Count > 0 && BookmarkFolders.IsContainer(segments[0]))
                segments.RemoveAt(0);

            return segments;
        }

        private static IReadOnlyList<string> ParseTags(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return Array.Empty<string>();

            return raw
                .Split(TagSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => t.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static CsvConfiguration CreateConfiguration() => new(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null,
            HeaderValidated = null,
            DetectColumnCountChanges = false
        };

        private static int FindColumn(string[]? header, string[] names)
        {
            if (header == null) return -1;
            foreach (var name in names)
            {
                var index = Array.FindIndex(header, h => h.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) return index;
            }
            return -1;
        }

        private static string? Field(CsvReader csv, int index)
        {
            if (index < 0 || !csv.TryGetField<string>(index, out var value) || string.IsNullOrWhiteSpace(value))
                return null;
            return value.Trim();
        }

        private static bool IsWebLink(string href) =>
            Uri.TryCreate(href, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
