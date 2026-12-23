using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sparnarok.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCreatureCustomEffects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CreatureCustomEffects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatureId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ExhaustionOnEnd = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    TurnTrigger = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "None"),
                    TriggerEffectType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "None"),
                    TriggerFormula = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreatureCustomEffects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CreatureCustomEffects_Creatures_CreatureId",
                        column: x => x.CreatureId,
                        principalTable: "Creatures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreatureCustomEffects_CreatureId_IsActive",
                table: "CreatureCustomEffects",
                columns: new[] { "CreatureId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_CreatureCustomEffects_CreatureId_TurnTrigger",
                table: "CreatureCustomEffects",
                columns: new[] { "CreatureId", "TurnTrigger" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CreatureCustomEffects");
        }
    }
}
