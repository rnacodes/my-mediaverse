namespace MyMediaVerse.Application.Services.Bookmarks
{
    /// <summary>
    /// Folder names that bookmark exports use as top-level containers. They carry no meaning as
    /// topics, so every bookmark parser skips them when they appear at the top of a folder path.
    /// </summary>
    public static class BookmarkFolders
    {
        // Browsers wrap everything in one or two container folders. Raindrop's "Unsorted"
        // collection is the same kind of catch-all, so it is skipped too.
        private static readonly HashSet<string> ContainerNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Bookmarks", "Bookmarks bar", "Bookmarks Toolbar", "Bookmarks Menu",
            "Other bookmarks", "Mobile bookmarks", "Menu",
            "Favorites", "Favorites Bar", "Favourites", "Imported", "Unfiled", "Unsorted"
        };

        /// <summary>Whether a top-level folder with this name is a container rather than a user folder.</summary>
        public static bool IsContainer(string? name) =>
            !string.IsNullOrWhiteSpace(name) && ContainerNames.Contains(name.Trim());
    }
}
