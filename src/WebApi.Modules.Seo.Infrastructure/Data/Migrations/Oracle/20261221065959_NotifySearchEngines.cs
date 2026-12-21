using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.Oracle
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
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Engine = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    Trigger = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    State = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Updated = table.Column<string>(type: "NCLOB", nullable: false),
                    Deleted = table.Column<string>(type: "NCLOB", nullable: false),
                    Reason = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    AttemptedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Attempts = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    HttpStatus = table.Column<int>(type: "NUMBER(10)", nullable: true),
                    Answer = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_notify_log", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "seo_notify_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Enabled = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    DebounceSeconds = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    SiteUrl = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    IndexNow = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    IndexNowEndpoint = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    IndexNowKeyRef = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                    SearchConsole = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    SearchConsoleProperty = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    IndexingApi = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    GoogleCredentialRef = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                    GoogleAccount = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    UpdatedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_notify_settings", x => x.Id);
                });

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
