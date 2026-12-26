using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMediaVerse.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEnrichmentOutcomeAndBookSeries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EnrichmentNotFoundCount",
                table: "Notes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "EnrichmentOutcome",
                table: "Notes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EnrichmentOutcomeReason",
                table: "Notes",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastEnrichmentAttemptAt",
                table: "Notes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SkipEnrichment",
                table: "Notes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "EnrichmentNotFoundCount",
                table: "MediaItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "EnrichmentOutcome",
                table: "MediaItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EnrichmentOutcomeReason",
                table: "MediaItems",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastEnrichmentAttemptAt",
                table: "MediaItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SkipEnrichment",
                table: "MediaItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SeriesName",
                table: "Books",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SeriesPosition",
                table: "Books",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            // The last-attempt time moves from the book and podcast tables to the shared
            // media item table. Copy the stored values across before the old columns go.
            migrationBuilder.Sql("""
                UPDATE "MediaItems" m
                SET "LastEnrichmentAttemptAt" = b."LastEnrichmentAttemptAt"
                FROM "Books" b
                WHERE b."Id" = m."Id" AND b."LastEnrichmentAttemptAt" IS NOT NULL;
                """);

            migrationBuilder.Sql("""
                UPDATE "MediaItems" m
                SET "LastEnrichmentAttemptAt" = p."LastEnrichmentAttemptAt"
                FROM "PodcastSeries" p
                WHERE p."Id" = m."Id" AND p."LastEnrichmentAttemptAt" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "LastEnrichmentAttemptAt",
                table: "PodcastSeries");

            migrationBuilder.DropColumn(
                name: "LastEnrichmentAttemptAt",
                table: "Books");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastEnrichmentAttemptAt",
                table: "PodcastSeries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastEnrichmentAttemptAt",
                table: "Books",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "Books" b
                SET "LastEnrichmentAttemptAt" = m."LastEnrichmentAttemptAt"
                FROM "MediaItems" m
                WHERE m."Id" = b."Id" AND m."LastEnrichmentAttemptAt" IS NOT NULL;
                """);

            migrationBuilder.Sql("""
                UPDATE "PodcastSeries" p
                SET "LastEnrichmentAttemptAt" = m."LastEnrichmentAttemptAt"
                FROM "MediaItems" m
                WHERE m."Id" = p."Id" AND m."LastEnrichmentAttemptAt" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "EnrichmentNotFoundCount",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "EnrichmentOutcome",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "EnrichmentOutcomeReason",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "LastEnrichmentAttemptAt",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "SkipEnrichment",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "EnrichmentNotFoundCount",
                table: "MediaItems");

            migrationBuilder.DropColumn(
                name: "EnrichmentOutcome",
                table: "MediaItems");

            migrationBuilder.DropColumn(
                name: "EnrichmentOutcomeReason",
                table: "MediaItems");

            migrationBuilder.DropColumn(
                name: "LastEnrichmentAttemptAt",
                table: "MediaItems");

            migrationBuilder.DropColumn(
                name: "SkipEnrichment",
                table: "MediaItems");

            migrationBuilder.DropColumn(
                name: "SeriesName",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "SeriesPosition",
                table: "Books");
        }
    }
}
