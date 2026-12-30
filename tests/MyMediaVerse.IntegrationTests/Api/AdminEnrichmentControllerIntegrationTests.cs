using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.DTOs;
using MyMediaVerse.IntegrationTests.Fixtures;
using MyMediaVerse.IntegrationTests.Helpers;

namespace MyMediaVerse.IntegrationTests.Api
{
    /// <summary>The enrichment attention list and its skip action over HTTP, against a real database.</summary>
    [Trait("Category", "Integration")]
    [Collection("Database")]
    public class AdminEnrichmentControllerIntegrationTests : IAsyncLifetime
    {
        private readonly ApiFactory _factory;
        private readonly HttpClient _client;
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public AdminEnrichmentControllerIntegrationTests(ApiFactory factory)
        {
            _factory = factory;
            _client = _factory.CreateClient();
        }

        public Task InitializeAsync() => _factory.ResetDatabaseAsync();

        public Task DisposeAsync() => Task.CompletedTask;

        private async Task<(Guid BookId, Guid NoteId)> SeedAsync()
        {
            var book = new Book { Title = "Missing Book", Author = "A", MediaType = MediaType.Book };
            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound, "No match on Google Books");
            var fine = new Book { Title = "Fine Book", Author = "B", MediaType = MediaType.Book };
            fine.RecordEnrichmentAttempt(EnrichmentOutcome.Enriched);
            var note = new Note { Slug = "broken-note", Title = "Broken Note", VaultName = "test-vault" };
            note.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, "The description service did not answer");

            await TestDataSeeder.SeedAsync(_factory, async context =>
            {
                context.AddRange(book, fine, note);
                await context.SaveChangesAsync();
            });
            return (book.Id, note.Id);
        }

        [Fact]
        public async Task GetAttentionList_ReturnsProblemItemsOfEveryKind_AndFiltersByType()
        {
            await SeedAsync();

            var all = await _client.GetFromJsonAsync<EnrichmentAttentionListDto>("/api/admin/enrichment/attention", _jsonOptions);
            all!.TotalCount.Should().Be(2);
            all.Items.Select(i => i.Title).Should().BeEquivalentTo("Missing Book", "Broken Note");
            all.Items.Single(i => i.Type == "Book").Outcome.Should().Be(EnrichmentOutcome.NotFound);

            var notes = await _client.GetFromJsonAsync<EnrichmentAttentionListDto>("/api/admin/enrichment/attention?type=Note", _jsonOptions);
            notes!.Items.Select(i => i.Title).Should().Equal("Broken Note");
            notes.Types.Should().HaveCount(2);
        }

        [Fact]
        public async Task SetSkip_SetsTheFlag_AndTheItemStaysOnTheList()
        {
            var (bookId, _) = await SeedAsync();

            var response = await _client.PutAsJsonAsync($"/api/admin/enrichment/attention/{bookId}/skip", new { skip = true });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var item = JsonSerializer.Deserialize<EnrichmentAttentionItemDto>(await response.Content.ReadAsStringAsync(), _jsonOptions);
            item!.SkipEnrichment.Should().BeTrue();

            var list = await _client.GetFromJsonAsync<EnrichmentAttentionListDto>("/api/admin/enrichment/attention?type=Book", _jsonOptions);
            list!.Items.Single().SkipEnrichment.Should().BeTrue();
        }

        [Fact]
        public async Task SetSkip_UnknownId_Returns404()
        {
            var response = await _client.PutAsJsonAsync($"/api/admin/enrichment/attention/{Guid.NewGuid()}/skip", new { skip = true });

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task MarkReviewed_ClearsTheMark_AndTheItemLeavesTheList()
        {
            var stub = new Book { Title = "Clippings Stub", Author = "Someone", MediaType = MediaType.Book };
            stub.MarkNeedsReview("Created from a Kindle clippings upload that matched no book or article");
            await TestDataSeeder.SeedAsync(_factory, async context =>
            {
                context.Add(stub);
                await context.SaveChangesAsync();
            });

            var before = await _client.GetFromJsonAsync<EnrichmentAttentionListDto>("/api/admin/enrichment/attention", _jsonOptions);
            before!.Items.Single().Outcome.Should().Be(EnrichmentOutcome.NeedsReview);

            var response = await _client.PutAsync($"/api/admin/enrichment/attention/{stub.Id}/reviewed", null);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var item = JsonSerializer.Deserialize<EnrichmentAttentionItemDto>(await response.Content.ReadAsStringAsync(), _jsonOptions);
            item!.Outcome.Should().BeNull();

            var after = await _client.GetFromJsonAsync<EnrichmentAttentionListDto>("/api/admin/enrichment/attention", _jsonOptions);
            after!.TotalCount.Should().Be(0);
        }

        [Fact]
        public async Task MarkReviewed_UnknownId_Returns404()
        {
            var response = await _client.PutAsync($"/api/admin/enrichment/attention/{Guid.NewGuid()}/reviewed", null);

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetAttentionList_WithoutALogin_Returns401()
        {
            var response = await _factory.CreateAnonymousClient().GetAsync("/api/admin/enrichment/attention");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }
}
