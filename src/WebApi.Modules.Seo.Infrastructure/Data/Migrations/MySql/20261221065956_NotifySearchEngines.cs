using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class NotifySearchEngines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "seo_notify_log",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Engine = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Trigger = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    State = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Updated = table.Column<string>(type: "longtext", nullable: false),
                    Deleted = table.Column<string>(type: "longtext", nullable: false),
                    Reason = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    DueAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AttemptedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    HttpStatus = table.Column<int>(type: "int", nullable: true),
                    Answer = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_notify_log", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "seo_notify_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Enabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    DebounceSeconds = table.Column<int>(type: "int", nullable: false),
                    SiteUrl = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    IndexNow = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    IndexNowEndpoint = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    IndexNowKeyRef = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: true),
                    SearchConsole = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SearchConsoleProperty = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    IndexingApi = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    GoogleCredentialRef = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: true),
                    GoogleAccount = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_notify_settings", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_seo_notify_log_TenantId",
                table: "seo_notify_log",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_notify_log_TenantId_CreatedAt",
                table: "seo_notify_log",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_notify_log_TenantId_State_DueAt",
                table: "seo_notify_log",
                columns: new[] { "TenantId", "State", "DueAt" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_notify_settings_TenantId",
                table: "seo_notify_settings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "seo_notify_log");

            migrationBuilder.DropTable(
                name: "seo_notify_settings");
        }
    }
}
