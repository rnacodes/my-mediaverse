using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using MyMediaVerse.Application.Services;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.Shared.Configuration;
using MyMediaVerse.Shared.Interfaces;
using MyMediaVerse.UnitTests.TestData;
using MyMediaVerse.UnitTests.TestHelpers;

namespace MyMediaVerse.UnitTests.Application
{
    [Trait("Category", "Unit")]
    public class AIServiceTests : InMemoryDbTestBase
    {
        private readonly IGradientAIClient _mockGradientClient;
        private readonly ILogger<AIService> _mockLogger;
        private readonly AIService _service;

        public AIServiceTests()
        {
            _mockGradientClient = Substitute.For<IGradientAIClient>();
            _mockLogger = Substitute.For<ILogger<AIService>>();
            var options = Options.Create(new NoteDescriptionGenerationOptions { DelayBetweenCallsMs = 0 });
            _service = new AIService(Context, _mockGradientClient, options, _mockLogger);
        }

        #region IsAvailableAsync

        [Fact]
        public async Task IsAvailableAsync_ClientAvailable_ReturnsTrue()
        {
            _mockGradientClient.IsAvailableAsync().Returns(true);

            var result = await _service.IsAvailableAsync();

            result.Should().BeTrue();
        }

        [Fact]
        public async Task IsAvailableAsync_ClientUnavailable_ReturnsFalse()
        {
            _mockGradientClient.IsAvailableAsync().Returns(false);

            var result = await _service.IsAvailableAsync();

            result.Should().BeFalse();
        }

        #endregion

        #region GenerateNoteDescriptionAsync

        [Fact]
        public async Task GenerateNoteDescriptionAsync_NoteNotFound_ReturnsNull()
        {
            var result = await _service.GenerateNoteDescriptionAsync(Guid.NewGuid());

            result.Should().BeNull();
        }

        [Fact]
        public async Task GenerateNoteDescriptionAsync_ValidNote_GeneratesDescription()
        {
            var note = TestDataFactory.CreateNote("Test Note", "test-note", "general");
            note.Content = "This is a detailed note about machine learning concepts and neural networks.";
            note.Tags = new List<string> { "ai", "machine-learning" };
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns("A comprehensive exploration of machine learning fundamentals.");

            var result = await _service.GenerateNoteDescriptionAsync(note.Id);

            result.Should().NotBeNullOrEmpty();
            result.Should().Be("A comprehensive exploration of machine learning fundamentals.");
        }

        [Fact]
        public async Task GenerateNoteDescriptionAsync_EmptyContent_ReturnsNull()
        {
            var note = TestDataFactory.CreateNote("Empty Note");
            note.Content = null;
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            var result = await _service.GenerateNoteDescriptionAsync(note.Id);

            // Service returns null when note has no content
            result.Should().BeNull();
        }

        [Fact]
        public async Task GenerateNoteDescriptionAsync_SavesDescription_ToDatabase()
        {
            var note = TestDataFactory.CreateNote("Test Note");
            note.Content = "Important content about technology";
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns("Generated description");

            await _service.GenerateNoteDescriptionAsync(note.Id);

            var updatedNote = Context.Notes.First(n => n.Id == note.Id);
            updatedNote.AiDescription.Should().Be("Generated description");
            updatedNote.EnrichmentOutcome.Should().Be(EnrichmentOutcome.Enriched);
            updatedNote.LastEnrichmentAttemptAt.Should().NotBeNull();
        }

        [Fact]
        public async Task GenerateNoteDescriptionAsync_EmptyAnswer_StoresSkippedWithTheReason()
        {
            var note = TestDataFactory.CreateNote("Short Note");
            note.Content = "ok";
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();
            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns("  ");

            var description = await _service.GenerateNoteDescriptionAsync(note.Id);

            description.Should().BeNull();
            var stored = Context.Notes.First(n => n.Id == note.Id);
            stored.EnrichmentOutcome.Should().Be(EnrichmentOutcome.Skipped);
            stored.EnrichmentOutcomeReason.Should().Be(AIService.EmptyDescriptionReason);
        }

        [Fact]
        public async Task GenerateNoteDescriptionAsync_AiError_StoresFailedWithTheReason_AndStillThrows()
        {
            var note = TestDataFactory.CreateNote("Unlucky Note");
            note.Content = "Some real content";
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();
            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns<string?>(_ => throw new HttpRequestException("rate limited"));

            var act = () => _service.GenerateNoteDescriptionAsync(note.Id);

            await act.Should().ThrowAsync<HttpRequestException>();
            var stored = Context.Notes.First(n => n.Id == note.Id);
            stored.EnrichmentOutcome.Should().Be(EnrichmentOutcome.Failed);
            stored.EnrichmentOutcomeReason.Should().Be("rate limited");
        }

        [Fact]
        public async Task GetNotesNeedingDescriptionCountAsync_LeavesOutNotesMarkedToSkip()
        {
            var note = TestDataFactory.CreateNote("Skipped Note");
            note.Content = "Some real content";
            note.SkipEnrichment = true;
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            (await _service.GetNotesNeedingDescriptionCountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task GenerateNoteDescriptionAsync_ReplacesExistingNonManualDescription()
        {
            var note = TestDataFactory.CreateNote("Test Note");
            note.Content = "Important content about technology";
            note.Description = "Earlier description";
            note.IsDescriptionManual = false;
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns("Generated description");

            await _service.GenerateNoteDescriptionAsync(note.Id);

            var updatedNote = Context.Notes.First(n => n.Id == note.Id);
            updatedNote.Description.Should().Be("Generated description");
        }

        [Fact]
        public async Task GenerateNoteDescriptionAsync_LeavesManualDescriptionAlone()
        {
            var note = TestDataFactory.CreateNote("Test Note");
            note.Content = "Important content about technology";
            note.Description = "Hand-written description";
            note.IsDescriptionManual = true;
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns("Generated description");

            await _service.GenerateNoteDescriptionAsync(note.Id);

            var updatedNote = Context.Notes.First(n => n.Id == note.Id);
            updatedNote.Description.Should().Be("Hand-written description");
            updatedNote.AiDescription.Should().Be("Generated description");
        }

        #endregion

        #region GenerateNoteDescriptionsBatchAsync

        [Fact]
        public async Task GenerateNoteDescriptionsBatchAsync_NoNotesNeeding_ReturnsZeroProcessed()
        {
            var result = await _service.GenerateNoteDescriptionsBatchAsync();

            result.Should().NotBeNull();
            result.TotalProcessed.Should().Be(0);
        }

        [Fact]
        public async Task GenerateNoteDescriptionsBatchAsync_WithNotes_ProcessesBatch()
        {
            var note = TestDataFactory.CreateNote("Need Description");
            note.Content = "Some content";
            note.AiDescription = null;
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns("Generated description");

            var result = await _service.GenerateNoteDescriptionsBatchAsync(batchSize: 10);

            result.Should().NotBeNull();
            result.TotalProcessed.Should().BeGreaterThanOrEqualTo(1);
        }

        [Fact]
        public async Task GenerateNoteDescriptionsBatchAsync_BlankNotesDoNotCrowdOutRealNotes()
        {
            // Arrange — two blank notes imported before the one note that has content
            var emptyNote = TestDataFactory.CreateNote("Empty");
            emptyNote.Content = "";
            emptyNote.DateImported = DateTime.UtcNow.AddDays(-3);

            var whitespaceNote = TestDataFactory.CreateNote("Whitespace");
            whitespaceNote.Content = "\n\n  ";
            whitespaceNote.DateImported = DateTime.UtcNow.AddDays(-2);

            var realNote = TestDataFactory.CreateNote("Real");
            realNote.Content = "Some content";
            realNote.DateImported = DateTime.UtcNow.AddDays(-1);

            Context.Notes.AddRange(emptyNote, whitespaceNote, realNote);
            await Context.SaveChangesAsync();

            _mockGradientClient.GenerateTextAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns("Generated description");

            // Act — a batch too small to reach the real note if blanks were selected
            var result = await _service.GenerateNoteDescriptionsBatchAsync(batchSize: 1);

            // Assert
            result.TotalProcessed.Should().Be(1);
            result.SuccessCount.Should().Be(1);
            Context.Notes.First(n => n.Id == realNote.Id).AiDescription.Should().Be("Generated description");
            (await _service.GetNotesNeedingDescriptionCountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task GenerateNoteDescriptionsBatchAsync_RespectsCancellationToken()
        {
            var note = TestDataFactory.CreateNote("Test");
            note.Content = "Content";
            note.AiDescription = null;
            Context.Notes.Add(note);
            await Context.SaveChangesAsync();

            var cts = new CancellationTokenSource();
            cts.Cancel();

            // Pre-cancelled token causes OperationCanceledException at EF query level
            Func<Task> act = async () => await _service.GenerateNoteDescriptionsBatchAsync(cancellationToken: cts.Token);

            await act.Should().ThrowAsync<OperationCanceledException>();
        }

        #endregion

        #region GetNotesNeedingDescriptionCountAsync

        [Fact]
        public async Task GetNotesNeedingDescriptionCountAsync_NoNotes_ReturnsZero()
        {
            var result = await _service.GetNotesNeedingDescriptionCountAsync();

            result.Should().Be(0);
        }

        [Fact]
        public async Task GetNotesNeedingDescriptionCountAsync_WithNotesNeedingDescription_ReturnsCount()
        {
            var noteWithDescription = TestDataFactory.CreateNote("Has Description");
            noteWithDescription.AiDescription = "Already has one";
            noteWithDescription.Content = "Content";

            var noteWithoutDescription = TestDataFactory.CreateNote("No Description");
            noteWithoutDescription.AiDescription = null;
            noteWithoutDescription.Content = "Some content";

            Context.Notes.AddRange(noteWithDescription, noteWithoutDescription);
            await Context.SaveChangesAsync();

            var result = await _service.GetNotesNeedingDescriptionCountAsync();

            result.Should().Be(1);
        }

        #endregion

        #region GetStatusAsync

        [Fact]
        public async Task GetStatusAsync_ReturnsStatus_WithGenerationModel()
        {
            _mockGradientClient.IsAvailableAsync().Returns(true);
            _mockGradientClient.GenerationModelName.Returns("gradient-model");

            var status = await _service.GetStatusAsync();

            status.IsAvailable.Should().BeTrue();
            status.GenerationModel.Should().Be("gradient-model");
            status.PendingNoteDescriptions.Should().Be(0);
        }

        #endregion
    }
}
