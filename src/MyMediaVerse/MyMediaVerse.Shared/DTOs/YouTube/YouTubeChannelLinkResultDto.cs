using System.Text.Json.Serialization;

namespace MyMediaVerse.Shared.DTOs.YouTube
{
    /// <summary>
    /// Result of a channel-link run: fills the publishing channel on stored YouTube videos that
    /// lack it, then links every unlinked video whose channel is stored. Shaped like the
    /// sync/import reporting contract. A completed run (per-item failures and a used-up quota
    /// included) is returned with 200; an aborted run with 500 and the same body.
    /// </summary>
    public class YouTubeChannelLinkResultDto
    {
        public const string LinkOperation = "youtube-link-channels";
        public const int MaxErrors = 20;

        /// <summary>False only when the run aborted: videos could not be read or the save failed.</summary>
        [JsonPropertyName("success")]
        public bool Success { get; set; } = true;

        /// <summary>Stable identifier of the operation for notifications and sync-state records.</summary>
        [JsonPropertyName("operation")]
        public string Operation { get; set; } = LinkOperation;

        /// <summary>Videos that gained their channel's YouTube id and name in this run.</summary>
        [JsonPropertyName("filledCount")]
        public int FilledCount { get; set; }

        /// <summary>Videos linked to a stored channel in this run.</summary>
        [JsonPropertyName("linkedCount")]
        public int LinkedCount { get; set; }

        /// <summary>
        /// Videos YouTube no longer returns (deleted or made private), so their channel can't be
        /// learned. They are kept, named in <see cref="Warnings"/>, and move to the back of the queue.
        /// </summary>
        [JsonPropertyName("notFoundCount")]
        public int NotFoundCount { get; set; }

        /// <summary>Videos whose YouTube request failed. They are tried again next run.</summary>
        [JsonPropertyName("failedCount")]
        public int FailedCount { get; set; }

        /// <summary>YouTube videos still without a channel id after this run.</summary>
        [JsonPropertyName("remainingCount")]
        public int RemainingCount { get; set; }

        /// <summary>
        /// True when YouTube's daily quota ran out while filling. Filling stopped there; linking
        /// (which needs no quota) still ran, and everything done so far was saved.
        /// </summary>
        [JsonPropertyName("quotaExceeded")]
        public bool QuotaExceeded { get; set; }

        /// <summary>Per-item failures, capped at <see cref="MaxErrors"/>.</summary>
        [JsonPropertyName("errors")]
        public List<string> Errors { get; set; } = new();

        [JsonPropertyName("warnings")]
        public List<string> Warnings { get; set; } = new();

        /// <summary>The fatal reason. Non-null only when <see cref="Success"/> is false.</summary>
        [JsonPropertyName("errorMessage")]
        public string? ErrorMessage { get; set; }

        [JsonPropertyName("startedAt")]
        public DateTime StartedAt { get; set; }

        /// <summary>Null when the run aborted.</summary>
        [JsonPropertyName("completedAt")]
        public DateTime? CompletedAt { get; set; }

        [JsonPropertyName("reindexTriggered")]
        public bool ReindexTriggered { get; set; }

        public void AddError(string message)
        {
            if (Errors.Count < MaxErrors) Errors.Add(message);
        }
    }
}
