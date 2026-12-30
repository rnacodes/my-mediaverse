namespace MyMediaVerse.Domain.Entities
{
    /// <summary>
    /// How the latest enrichment attempt for an item ended.
    /// Appended, never reordered: the column stores the integer value.
    /// </summary>
    public enum EnrichmentOutcome
    {
        /// <summary>The source had the item and the fill completed.</summary>
        Enriched = 0,

        /// <summary>The source had the item but not everything wanted (a book with no description).</summary>
        FoundIncomplete = 1,

        /// <summary>The source was asked and had no match.</summary>
        NotFound = 2,

        /// <summary>The attempt ended in an error: a timeout, a rate limit, an unreadable feed.</summary>
        Failed = 3,

        /// <summary>Nothing was attempted because the item has nothing to look up with.</summary>
        Skipped = 4,

        /// <summary>
        /// Nothing was attempted: the item was created by an import that could not match it to
        /// anything, and waits for a person to look at it. Scheduled runs leave it alone until
        /// it is marked as reviewed.
        /// </summary>
        NeedsReview = 5
    }

    /// <summary>
    /// The latest enrichment attempt, kept on the item itself. Only the most recent attempt is
    /// stored; there is no history.
    /// </summary>
    public interface IEnrichmentTracked
    {
        EnrichmentOutcome? EnrichmentOutcome { get; set; }

        /// <summary>Plain-language detail for the outcome, such as "feed is larger than 5 MB".</summary>
        string? EnrichmentOutcomeReason { get; set; }

        /// <summary>UTC time of the latest attempt, whatever its outcome.</summary>
        DateTime? LastEnrichmentAttemptAt { get; set; }

        /// <summary>Not-found attempts in a row. Reset when the source finds the item.</summary>
        int EnrichmentNotFoundCount { get; set; }

        /// <summary>
        /// When true, the scheduled enrichment runs leave the item alone. Set by hand, or
        /// automatically after <see cref="EnrichmentTracking.AutoSkipAfterNotFound"/> not-found
        /// attempts in a row.
        /// </summary>
        bool SkipEnrichment { get; set; }
    }

    public static class EnrichmentTracking
    {
        /// <summary>Not-found attempts in a row after which an item stops being looked up.</summary>
        public const int AutoSkipAfterNotFound = 3;

        public const int ReasonMaxLength = 500;

        /// <summary>
        /// Stores the outcome of an attempt that just finished. A not-found outcome counts toward
        /// the automatic skip; a found outcome resets the count. A failure leaves the count alone,
        /// because an error says nothing about whether the source has the item.
        /// </summary>
        public static void RecordEnrichmentAttempt(
            this IEnrichmentTracked item, EnrichmentOutcome outcome, string? reason = null, DateTime? attemptedAt = null)
        {
            item.EnrichmentOutcome = outcome;
            item.EnrichmentOutcomeReason = Shorten(reason);
            item.LastEnrichmentAttemptAt = attemptedAt ?? DateTime.UtcNow;

            switch (outcome)
            {
                case EnrichmentOutcome.NotFound:
                    item.EnrichmentNotFoundCount++;
                    if (item.EnrichmentNotFoundCount >= AutoSkipAfterNotFound)
                    {
                        item.SkipEnrichment = true;
                    }
                    break;

                case EnrichmentOutcome.Enriched:
                case EnrichmentOutcome.FoundIncomplete:
                    item.EnrichmentNotFoundCount = 0;
                    break;
            }
        }

        /// <summary>
        /// Marks an item for a person to look at. Scheduled enrichment leaves it out until
        /// <see cref="ClearNeedsReview"/> is called or the item is enriched by hand.
        /// </summary>
        public static void MarkNeedsReview(this IEnrichmentTracked item, string reason, DateTime? markedAt = null)
        {
            item.EnrichmentOutcome = EnrichmentOutcome.NeedsReview;
            item.EnrichmentOutcomeReason = Shorten(reason);
            item.LastEnrichmentAttemptAt = markedAt ?? DateTime.UtcNow;
        }

        /// <summary>
        /// Removes the review mark, leaving the item as if it had never been attempted, so the
        /// next scheduled run picks it up. Does nothing, and returns false, when the item is
        /// not marked for review.
        /// </summary>
        public static bool ClearNeedsReview(this IEnrichmentTracked item)
        {
            if (item.EnrichmentOutcome != EnrichmentOutcome.NeedsReview) return false;

            item.EnrichmentOutcome = null;
            item.EnrichmentOutcomeReason = null;
            item.LastEnrichmentAttemptAt = null;
            return true;
        }

        private static string? Shorten(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) return null;

            var trimmed = reason.Trim();
            return trimmed.Length <= ReasonMaxLength ? trimmed : trimmed[..ReasonMaxLength];
        }

        /// <summary>
        /// Applies a skip choice made by hand. Null leaves the item as it is. Turning the
        /// flag off also clears the not-found count, so the item gets a fresh set of attempts
        /// before the flag can set itself again.
        /// </summary>
        public static void ApplySkipEnrichmentChoice(this IEnrichmentTracked item, bool? skip)
        {
            if (skip is null || skip == item.SkipEnrichment) return;

            item.SkipEnrichment = skip.Value;
            if (!skip.Value)
            {
                item.EnrichmentNotFoundCount = 0;
            }
        }
    }
}
