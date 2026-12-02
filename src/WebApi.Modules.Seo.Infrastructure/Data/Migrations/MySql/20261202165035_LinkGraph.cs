using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class LinkGraph : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "seo_cornerstones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    MarkedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    MarkedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_cornerstones", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "seo_links",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "int", nullable: false),
                    Culture = table.Column<string>(type: "varchar(35)", maxLength: 35, nullable: false),
                    Href = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    Path = table.Column<string>(type: "varchar(600)", maxLength: 600, nullable: true),
                    TargetPostId = table.Column<int>(type: "int", nullable: true),
                    Anchor = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Keyword = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    ConceptId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    Rel = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    FoundAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LastChecked = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Status = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_links", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "seo_post_concepts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "int", nullable: false),
                    ConceptId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    From = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_post_concepts", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "seo_post_pages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "int", nullable: false),
                    Culture = table.Column<string>(type: "varchar(35)", maxLength: 35, nullable: false),
                    Path = table.Column<string>(type: "varchar(600)", maxLength: 600, nullable: false),
                    Title = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_post_pages", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "seo_posts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "int", nullable: false),
                    PublicId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PostKind = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    Title = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Section = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CornerstoneValue = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    IndexedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seo_posts", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_seo_cornerstones_TenantId",
                table: "seo_cornerstones",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_cornerstones_TenantId_PostId",
                table: "seo_cornerstones",
                columns: new[] { "TenantId", "PostId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_seo_links_TenantId",
                table: "seo_links",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_links_TenantId_Path",
                table: "seo_links",
                columns: new[] { "TenantId", "Path" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_links_TenantId_PostId",
                table: "seo_links",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_links_TenantId_TargetPostId",
                table: "seo_links",
                columns: new[] { "TenantId", "TargetPostId" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_post_concepts_TenantId",
                table: "seo_post_concepts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_post_concepts_TenantId_ConceptId",
                table: "seo_post_concepts",
                columns: new[] { "TenantId", "ConceptId" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_post_concepts_TenantId_PostId",
                table: "seo_post_concepts",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_post_pages_TenantId",
                table: "seo_post_pages",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_post_pages_TenantId_Path",
                table: "seo_post_pages",
                columns: new[] { "TenantId", "Path" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_post_pages_TenantId_PostId",
                table: "seo_post_pages",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_seo_posts_TenantId",
                table: "seo_posts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_seo_posts_TenantId_PostId",
                table: "seo_posts",
                columns: new[] { "TenantId", "PostId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_seo_posts_TenantId_PublicId",
                table: "seo_posts",
                columns: new[] { "TenantId", "PublicId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "seo_cornerstones");

            migrationBuilder.DropTable(
                name: "seo_links");

            migrationBuilder.DropTable(
                name: "seo_post_concepts");

            migrationBuilder.DropTable(
                name: "seo_post_pages");

            migrationBuilder.DropTable(
                name: "seo_posts");
        }
    }
}
