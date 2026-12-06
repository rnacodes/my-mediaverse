using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMediaVerse.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVideoChannelExternalIdAndTitle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChannelExternalId",
                table: "Videos",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChannelTitle",
                table: "Videos",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Videos_ChannelExternalId",
                table: "Videos",
                column: "ChannelExternalId",
                filter: "\"ChannelExternalId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Videos_ChannelExternalId",
                table: "Videos");

            migrationBuilder.DropColumn(
                name: "ChannelExternalId",
                table: "Videos");

            migrationBuilder.DropColumn(
                name: "ChannelTitle",
                table: "Videos");
        }
    }
}
