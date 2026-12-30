using Microsoft.EntityFrameworkCore;
using MyMediaVerse.Application.Interfaces;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.DTOs;

namespace MyMediaVerse.Application.Services
{
    public class EnrichmentAttentionService : IEnrichmentAttentionService
    {
        public const string NoteType = "Note";
        public const int DefaultPageSize = 50;
        public const int MaxPageSize = 200;

        /// <summary>Shown for a skipped item that has no stored reason.</summary>
        public const string SkippedByHandReason = "Set to skip";

        private readonly IApplicationDbContext _context;

        public EnrichmentAttentionService(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<EnrichmentAttentionListDto> GetAttentionListAsync(string? type, string? reason, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = pageSize <= 0 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);

            // Only a few columns are read, and the list holds exceptions rather than the whole
            // library, so both sources are loaded and then merged in memory.
            var media = await _context.MediaItems
                .AsNoTracking()
                .Where(m => m.SkipEnrichment
                    || m.EnrichmentOutcome == EnrichmentOutcome.NotFound
                    || m.EnrichmentOutcome == EnrichmentOutcome.FoundIncomplete
                    || m.EnrichmentOutcome == EnrichmentOutcome.Failed
                    || m.EnrichmentOutcome == EnrichmentOutcome.NeedsReview)
                .Select(m => new
                {
                    m.Id,
                    m.MediaType,
                    m.Title,
                    m.EnrichmentOutcome,
                    m.EnrichmentOutcomeReason,
                    m.LastEnrichmentAttemptAt,
                    m.EnrichmentNotFoundCount,
                    m.SkipEnrichment
                })
                .ToListAsync();

            var notes = await _context.Notes
                .AsNoTracking()
                .Where(n => n.SkipEnrichment
                    || n.EnrichmentOutcome == EnrichmentOutcome.NotFound
                    || n.EnrichmentOutcome == EnrichmentOutcome.FoundIncomplete
                    || n.EnrichmentOutcome == EnrichmentOutcome.Failed
                    || n.EnrichmentOutcome == EnrichmentOutcome.NeedsReview)
                .Select(n => new
                {
                    n.Id,
                    n.Slug,
                    n.Title,
                    n.EnrichmentOutcome,
                    n.EnrichmentOutcomeReason,
                    n.LastEnrichmentAttemptAt,
                    n.EnrichmentNotFoundCount,
                    n.SkipEnrichment
                })
                .ToListAsync();

            var all = media
                .Select(m => new EnrichmentAttentionItemDto
                {
                    Id = m.Id,
                    Type = m.MediaType.ToString(),
                    Title = m.Title,
                    Outcome = m.EnrichmentOutcome,
                    Reason = ReasonOrDefault(m.EnrichmentOutcomeReason, m.SkipEnrichment),
                    LastAttemptAt = m.LastEnrichmentAttemptAt,
                    NotFoundCount = m.EnrichmentNotFoundCount,
                    SkipEnrichment = m.SkipEnrichment
                })
                .Concat(notes.Select(n => new EnrichmentAttentionItemDto
                {
                    Id = n.Id,
                    Type = NoteType,
                    Title = n.Title,
                    Slug = n.Slug,
                    Outcome = n.EnrichmentOutcome,
                    Reason = ReasonOrDefault(n.EnrichmentOutcomeReason, n.SkipEnrichment),
                    LastAttemptAt = n.LastEnrichmentAttemptAt,
                    NotFoundCount = n.EnrichmentNotFoundCount,
                    SkipEnrichment = n.SkipEnrichment
                }))
                .ToList();

            IEnumerable<EnrichmentAttentionItemDto> filtered = all;
            if (!string.IsNullOrWhiteSpace(type))
            {
                filtered = filtered.Where(i => string.Equals(i.Type, type.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(reason))
            {
                filtered = filtered.Where(i => string.Equals(i.Reason, reason.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            var ordered = filtered
                .OrderByDescending(i => i.LastAttemptAt ?? DateTime.MinValue)
                .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new EnrichmentAttentionListDto
            {
                Items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
                TotalCount = ordered.Count,
                Page = page,
                PageSize = pageSize,
                Types = Facets(all.Select(i => i.Type)),
                Reasons = Facets(all.Where(i => i.Reason != null).Select(i => i.Reason!))
            };
        }

        public Task<EnrichmentAttentionItemDto?> SetSkipAsync(Guid id, bool skip) =>
            ChangeAsync(id, item => item.ApplySkipEnrichmentChoice(skip));

        public Task<EnrichmentAttentionItemDto?> MarkReviewedAsync(Guid id) =>
            ChangeAsync(id, item => item.ClearNeedsReview());

        /// <summary>Applies a change to the media item or note with the id, saves it and returns the item as listed.</summary>
        private async Task<EnrichmentAttentionItemDto?> ChangeAsync(Guid id, Action<IEnrichmentTracked> change)
        {
            var media = await _context.MediaItems.FirstOrDefaultAsync(m => m.Id == id);
            if (media != null)
            {
                change(media);
                await _context.SaveChangesAsync();
                return new EnrichmentAttentionItemDto
                {
                    Id = media.Id,
                    Type = media.MediaType.ToString(),
                    Title = media.Title,
                    Outcome = media.EnrichmentOutcome,
                    Reason = ReasonOrDefault(media.EnrichmentOutcomeReason, media.SkipEnrichment),
                    LastAttemptAt = media.LastEnrichmentAttemptAt,
                    NotFoundCount = media.EnrichmentNotFoundCount,
                    SkipEnrichment = media.SkipEnrichment
                };
            }

            var note = await _context.Notes.FirstOrDefaultAsync(n => n.Id == id);
            if (note == null) return null;

            change(note);
            await _context.SaveChangesAsync();
            return new EnrichmentAttentionItemDto
            {
                Id = note.Id,
                Type = NoteType,
                Title = note.Title,
                Slug = note.Slug,
                Outcome = note.EnrichmentOutcome,
                Reason = ReasonOrDefault(note.EnrichmentOutcomeReason, note.SkipEnrichment),
                LastAttemptAt = note.LastEnrichmentAttemptAt,
                NotFoundCount = note.EnrichmentNotFoundCount,
                SkipEnrichment = note.SkipEnrichment
            };
        }

        private static string? ReasonOrDefault(string? reason, bool skip) =>
            !string.IsNullOrWhiteSpace(reason) ? reason : (skip ? SkippedByHandReason : null);

        private static List<EnrichmentAttentionFacetDto> Facets(IEnumerable<string> values) =>
            values
                .GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
                .Select(g => new EnrichmentAttentionFacetDto { Value = g.Key, Count = g.Count() })
                .OrderByDescending(f => f.Count)
                .ThenBy(f => f.Value, StringComparer.OrdinalIgnoreCase)
                .ToList();
    }
}
