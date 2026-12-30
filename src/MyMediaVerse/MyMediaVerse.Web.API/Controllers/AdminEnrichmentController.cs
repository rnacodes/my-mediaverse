using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMediaVerse.Application.Interfaces;
using MyMediaVerse.DTOs;

namespace MyMediaVerse.Web.API.Controllers
{
    [ApiController]
    [Route("api/admin/enrichment")]
    [Authorize]
    public class AdminEnrichmentController : ControllerBase
    {
        private readonly IEnrichmentAttentionService _attentionService;
        private readonly ILogger<AdminEnrichmentController> _logger;

        public AdminEnrichmentController(
            IEnrichmentAttentionService attentionService,
            ILogger<AdminEnrichmentController> logger)
        {
            _attentionService = attentionService;
            _logger = logger;
        }

        /// <summary>
        /// Lists items whose latest enrichment attempt found nothing, found too little or failed,
        /// plus items waiting for review and items set to be skipped. Most recent attempt first.
        /// </summary>
        /// <param name="type">A media type name or "Note". Omit for every type.</param>
        /// <param name="reason">The exact reason text. Omit for every reason.</param>
        [HttpGet("attention")]
        public async Task<ActionResult<EnrichmentAttentionListDto>> GetAttentionList(
            [FromQuery] string? type = null,
            [FromQuery] string? reason = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 50)
        {
            try
            {
                return Ok(await _attentionService.GetAttentionListAsync(type, reason, page, pageSize));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading the enrichment attention list");
                return StatusCode(500, new { error = "Failed to load the enrichment attention list" });
            }
        }

        /// <summary>
        /// Sets or clears the skip flag on a media item or note. Clearing it also resets the
        /// not-found count, so scheduled runs try the item again.
        /// </summary>
        [HttpPut("attention/{id}/skip")]
        public async Task<ActionResult<EnrichmentAttentionItemDto>> SetSkip(Guid id, [FromBody] SetSkipEnrichmentDto dto)
        {
            try
            {
                var item = await _attentionService.SetSkipAsync(id, dto.Skip);
                if (item == null)
                {
                    return NotFound(new { error = $"No media item or note has the id {id}" });
                }

                return Ok(item);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error setting the skip flag on {Id}", id);
                return StatusCode(500, new { error = "Failed to update the skip flag" });
            }
        }

        /// <summary>
        /// Clears the "needs review" mark on a media item or note, so scheduled runs enrich it
        /// as normal. An item that is not marked for review is returned unchanged.
        /// </summary>
        [HttpPut("attention/{id}/reviewed")]
        public async Task<ActionResult<EnrichmentAttentionItemDto>> MarkReviewed(Guid id)
        {
            try
            {
                var item = await _attentionService.MarkReviewedAsync(id);
                if (item == null)
                {
                    return NotFound(new { error = $"No media item or note has the id {id}" });
                }

                return Ok(item);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking {Id} as reviewed", id);
                return StatusCode(500, new { error = "Failed to mark the item as reviewed" });
            }
        }
    }
}
