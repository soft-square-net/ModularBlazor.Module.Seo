using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class SeoPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "seo_integration_inbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_integration_inbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "seo_integration_outbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Envelope = table.Column<string>(type: "NCLOB", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Attempts = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastError = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_integration_outbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "seo_policies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Document = table.Column<string>(type: "NCLOB", nullable: false),
                    UpdatedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_policies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "seo_policy_versions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    PolicyId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Number = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Document = table.Column<string>(type: "NCLOB", nullable: false),
                    SavedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Comment = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_policy_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_seo_policy_versions_seo_policies_PolicyId",
                        column: x => x.PolicyId,
                        principalTable: "seo_policies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_seo_integration_inbox_ProcessedAt",
                table: "seo_integration_inbox",
                column: "ProcessedAt");

            migrationBuilder.CreateIndex(
                name: "IX_seo_integration_outbox_SentAt_OccurredAt",
                table: "seo_integration_outbox",
                columns: new[] { "SentAt", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_policies_TenantId",
                table: "seo_policies",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_seo_policy_versions_PolicyId",
                table: "seo_policy_versions",
                column: "PolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_policy_versions_TenantId",
                table: "seo_policy_versions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_policy_versions_TenantId_Number",
                table: "seo_policy_versions",
                columns: new[] { "TenantId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "seo_integration_inbox");

            migrationBuilder.DropTable(
                name: "seo_integration_outbox");

            migrationBuilder.DropTable(
                name: "seo_policy_versions");

            migrationBuilder.DropTable(
                name: "seo_policies");
        }
    }
}
