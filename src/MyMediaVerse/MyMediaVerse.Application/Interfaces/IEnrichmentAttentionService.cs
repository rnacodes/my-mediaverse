using MyMediaVerse.DTOs;

namespace MyMediaVerse.Application.Interfaces
{
    public interface IEnrichmentAttentionService
    {
        /// <summary>
        /// Lists media items and notes that need a look: the latest attempt found nothing, found
        /// too little or failed, the item waits for review, or it is set to be skipped.
        /// </summary>
        /// <param name="type">A media type name or "Note"; null or blank for every type.</param>
        /// <param name="reason">The exact reason text to keep; null or blank for every reason.</param>
        Task<EnrichmentAttentionListDto> GetAttentionListAsync(string? type, string? reason, int page, int pageSize);

        /// <summary>Sets or clears the skip flag on a media item or note. Returns null when no item has the id.</summary>
        Task<EnrichmentAttentionItemDto?> SetSkipAsync(Guid id, bool skip);

        /// <summary>
        /// Clears the "needs review" mark on a media item or note, so scheduled runs treat it as
        /// never attempted. An item without the mark is returned unchanged. Returns null when no
        /// item has the id.
        /// </summary>
        Task<EnrichmentAttentionItemDto?> MarkReviewedAsync(Guid id);
    }
}
