using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class KeywordSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "seo_suggestion_dismissals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Key = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    DismissedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    DismissedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_suggestion_dismissals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "seo_suggestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Culture = table.Column<string>(type: "NVARCHAR2(35)", maxLength: 35, nullable: false),
                    Language = table.Column<string>(type: "NVARCHAR2(8)", maxLength: 8, nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Answers = table.Column<string>(type: "NCLOB", nullable: false),
                    ComputedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_suggestions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_seo_suggestion_dismissals_TenantId",
                table: "seo_suggestion_dismissals",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_suggestion_dismissals_TenantId_PostId_Key",
                table: "seo_suggestion_dismissals",
                columns: new[] { "TenantId", "PostId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_seo_suggestions_TenantId",
                table: "seo_suggestions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_suggestions_TenantId_PostId_Culture_Language",
                table: "seo_suggestions",
                columns: new[] { "TenantId", "PostId", "Culture", "Language" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "seo_suggestion_dismissals");

            migrationBuilder.DropTable(
                name: "seo_suggestions");
        }
    }
}
