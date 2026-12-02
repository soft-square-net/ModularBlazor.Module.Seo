using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class KeywordSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "suggestion_dismissals",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "int", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DismissedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DismissedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suggestion_dismissals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "suggestions",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "int", nullable: false),
                    Culture = table.Column<string>(type: "nvarchar(35)", maxLength: 35, nullable: false),
                    Language = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Answers = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ComputedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suggestions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_suggestion_dismissals_TenantId",
                schema: "seo",
                table: "suggestion_dismissals",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_suggestion_dismissals_TenantId_PostId_Key",
                schema: "seo",
                table: "suggestion_dismissals",
                columns: new[] { "TenantId", "PostId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suggestions_TenantId",
                schema: "seo",
                table: "suggestions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_suggestions_TenantId_PostId_Culture_Language",
                schema: "seo",
                table: "suggestions",
                columns: new[] { "TenantId", "PostId", "Culture", "Language" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "suggestion_dismissals",
                schema: "seo");

            migrationBuilder.DropTable(
                name: "suggestions",
                schema: "seo");
        }
    }
}
