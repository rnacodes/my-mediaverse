using AwesomeAssertions;
using MyMediaVerse.Domain.Entities;
using MyMediaVerse.UnitTests.TestData;

namespace MyMediaVerse.UnitTests.Domain
{
    [Trait("Category", "Unit")]
    public class EnrichmentTrackingTests
    {
        [Fact]
        public void RecordEnrichmentAttempt_StoresTheOutcomeReasonAndTime()
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");
            var at = new DateTime(2026, 12, 26, 9, 30, 0, DateTimeKind.Utc);

            book.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, "  feed is larger than 5 MB  ", at);

            book.EnrichmentOutcome.Should().Be(EnrichmentOutcome.Failed);
            book.EnrichmentOutcomeReason.Should().Be("feed is larger than 5 MB");
            book.LastEnrichmentAttemptAt.Should().Be(at);
        }

        [Fact]
        public void RecordEnrichmentAttempt_ANewOutcomeReplacesTheOldReason()
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");
            book.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, "timeout");

            book.RecordEnrichmentAttempt(EnrichmentOutcome.Enriched);

            book.EnrichmentOutcome.Should().Be(EnrichmentOutcome.Enriched);
            book.EnrichmentOutcomeReason.Should().BeNull();
        }

        [Fact]
        public void RecordEnrichmentAttempt_NotFound_MarksToSkipOnTheThirdMissInARow()
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");

            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound);
            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound);
            book.SkipEnrichment.Should().BeFalse();

            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound);

            book.EnrichmentNotFoundCount.Should().Be(EnrichmentTracking.AutoSkipAfterNotFound);
            book.SkipEnrichment.Should().BeTrue();
        }

        [Theory]
        [InlineData(EnrichmentOutcome.Enriched)]
        [InlineData(EnrichmentOutcome.FoundIncomplete)]
        public void RecordEnrichmentAttempt_Found_ResetsTheMissCount(EnrichmentOutcome found)
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");
            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound);
            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound);

            book.RecordEnrichmentAttempt(found);

            book.EnrichmentNotFoundCount.Should().Be(0);
        }

        [Theory]
        [InlineData(EnrichmentOutcome.Failed)]
        [InlineData(EnrichmentOutcome.Skipped)]
        public void RecordEnrichmentAttempt_FailedOrSkipped_LeavesTheMissCountAlone(EnrichmentOutcome outcome)
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");
            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound);
            book.RecordEnrichmentAttempt(EnrichmentOutcome.NotFound);

            book.RecordEnrichmentAttempt(outcome, "an error");

            book.EnrichmentNotFoundCount.Should().Be(2);
            book.SkipEnrichment.Should().BeFalse();
        }

        [Fact]
        public void RecordEnrichmentAttempt_CutsAReasonLongerThanTheColumn()
        {
            var note = TestDataFactory.CreateNote("Any Note");

            note.RecordEnrichmentAttempt(EnrichmentOutcome.Failed, new string('x', EnrichmentTracking.ReasonMaxLength + 50));

            note.EnrichmentOutcomeReason.Should().HaveLength(EnrichmentTracking.ReasonMaxLength);
        }

        [Fact]
        public void ApplySkipEnrichmentChoice_Null_LeavesTheItemAsItIs()
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");
            book.SkipEnrichment = true;
            book.EnrichmentNotFoundCount = 3;

            book.ApplySkipEnrichmentChoice(null);

            book.SkipEnrichment.Should().BeTrue();
            book.EnrichmentNotFoundCount.Should().Be(3);
        }

        [Fact]
        public void ApplySkipEnrichmentChoice_TurningTheFlagOff_ClearsTheMissCount()
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");
            book.SkipEnrichment = true;
            book.EnrichmentNotFoundCount = 3;

            book.ApplySkipEnrichmentChoice(false);

            book.SkipEnrichment.Should().BeFalse();
            book.EnrichmentNotFoundCount.Should().Be(0);
        }

        [Fact]
        public void ApplySkipEnrichmentChoice_TurningTheFlagOn_KeepsTheMissCount()
        {
            var book = TestDataFactory.CreateBook("Any Book", "Any Author");
            book.EnrichmentNotFoundCount = 1;

            book.ApplySkipEnrichmentChoice(true);

            book.SkipEnrichment.Should().BeTrue();
            book.EnrichmentNotFoundCount.Should().Be(1);
        }
    }
}
