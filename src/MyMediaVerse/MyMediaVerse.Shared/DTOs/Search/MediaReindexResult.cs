namespace MyMediaVerse.Shared.DTOs.Search
{
    /// <summary>
    /// Outcome of a bulk reindex of the media collection, for the whole library or one media type.
    /// </summary>
    public class MediaReindexResult
    {
        /// <summary>The media type that was reindexed, or null when the run covered every type.</summary>
        public string? MediaType { get; set; }

        /// <summary>Documents the search index accepted.</summary>
        public int IndexedCount { get; set; }

        /// <summary>Documents that were rejected, plus every document of a chunk whose request failed.</summary>
        public int FailedCount { get; set; }

        /// <summary>How many import requests the run was split into.</summary>
        public int Chunks { get; set; }

        /// <summary>Chunks whose import request failed outright (timeout, connection error).</summary>
        public int FailedChunks { get; set; }

        /// <summary>Index entries removed because their source row no longer exists.</summary>
        public int RemovedCount { get; set; }
    }
}
