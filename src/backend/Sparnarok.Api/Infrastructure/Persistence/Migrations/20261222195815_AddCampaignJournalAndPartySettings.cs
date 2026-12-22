using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sparnarok.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCampaignJournalAndPartySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowPlayerJournalContributions",
                table: "Parties",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "AllowedPlayerJournalCategories",
                table: "Parties",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "Npc,Location,Quest,Lore");

            migrationBuilder.CreateTable(
                name: "CampaignJournalEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ContentMarkdown = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Active"),
                    IsVisibleToPlayers = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    Tags = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignJournalEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampaignJournalEntries_Parties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CampaignJournalEntries_Users_AuthorUserId",
                        column: x => x.AuthorUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignJournalEntries_AuthorUserId",
                table: "CampaignJournalEntries",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignJournalEntries_PartyId_AuthorUserId",
                table: "CampaignJournalEntries",
                columns: new[] { "PartyId", "AuthorUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignJournalEntries_PartyId_IsVisibleToPlayers_Category",
                table: "CampaignJournalEntries",
                columns: new[] { "PartyId", "IsVisibleToPlayers", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignJournalEntries_PartyId_UpdatedAt",
                table: "CampaignJournalEntries",
                columns: new[] { "PartyId", "UpdatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CampaignJournalEntries");

            migrationBuilder.DropColumn(
                name: "AllowPlayerJournalContributions",
                table: "Parties");

            migrationBuilder.DropColumn(
                name: "AllowedPlayerJournalCategories",
                table: "Parties");
        }
    }
}
