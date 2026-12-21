using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class NotifySearchEngines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notify_log",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Engine = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Trigger = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Updated = table.Column<string>(type: "text", nullable: false),
                    Deleted = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AttemptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    HttpStatus = table.Column<int>(type: "integer", nullable: true),
                    Answer = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notify_log", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "notify_settings",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    DebounceSeconds = table.Column<int>(type: "integer", nullable: false),
                    SiteUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IndexNow = table.Column<bool>(type: "boolean", nullable: false),
                    IndexNowEndpoint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IndexNowKeyRef = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    SearchConsole = table.Column<bool>(type: "boolean", nullable: false),
                    SearchConsoleProperty = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IndexingApi = table.Column<bool>(type: "boolean", nullable: false),
                    GoogleCredentialRef = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    GoogleAccount = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notify_settings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notify_log_TenantId",
                schema: "seo",
                table: "notify_log",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_notify_log_TenantId_CreatedAt",
                schema: "seo",
                table: "notify_log",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_notify_log_TenantId_State_DueAt",
                schema: "seo",
                table: "notify_log",
                columns: new[] { "TenantId", "State", "DueAt" });

            migrationBuilder.CreateIndex(
                name: "IX_notify_settings_TenantId",
                schema: "seo",
                table: "notify_settings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notify_log",
                schema: "seo");

            migrationBuilder.DropTable(
                name: "notify_settings",
                schema: "seo");
        }
    }
}
