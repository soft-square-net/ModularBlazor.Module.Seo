using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class LinkGraph : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cornerstones",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MarkedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    MarkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cornerstones", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "links",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "integer", nullable: false),
                    Culture = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    Href = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Path = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    TargetPostId = table.Column<int>(type: "integer", nullable: true),
                    Anchor = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Keyword = table.Column<bool>(type: "boolean", nullable: false),
                    ConceptId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Rel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FoundAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastChecked = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_links", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "post_concepts",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "integer", nullable: false),
                    ConceptId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    From = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_post_concepts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "post_pages",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "integer", nullable: false),
                    Culture = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    Path = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    Title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_post_pages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "posts",
                schema: "seo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PostId = table.Column<int>(type: "integer", nullable: false),
                    PublicId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PostKind = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Section = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CornerstoneValue = table.Column<bool>(type: "boolean", nullable: false),
                    IndexedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_posts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cornerstones_TenantId",
                schema: "seo",
                table: "cornerstones",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_cornerstones_TenantId_PostId",
                schema: "seo",
                table: "cornerstones",
                columns: new[] { "TenantId", "PostId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_links_TenantId",
                schema: "seo",
                table: "links",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_links_TenantId_Path",
                schema: "seo",
                table: "links",
                columns: new[] { "TenantId", "Path" });

            migrationBuilder.CreateIndex(
                name: "IX_links_TenantId_PostId",
                schema: "seo",
                table: "links",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_links_TenantId_TargetPostId",
                schema: "seo",
                table: "links",
                columns: new[] { "TenantId", "TargetPostId" });

            migrationBuilder.CreateIndex(
                name: "IX_post_concepts_TenantId",
                schema: "seo",
                table: "post_concepts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_post_concepts_TenantId_ConceptId",
                schema: "seo",
                table: "post_concepts",
                columns: new[] { "TenantId", "ConceptId" });

            migrationBuilder.CreateIndex(
                name: "IX_post_concepts_TenantId_PostId",
                schema: "seo",
                table: "post_concepts",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_post_pages_TenantId",
                schema: "seo",
                table: "post_pages",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_post_pages_TenantId_Path",
                schema: "seo",
                table: "post_pages",
                columns: new[] { "TenantId", "Path" });

            migrationBuilder.CreateIndex(
                name: "IX_post_pages_TenantId_PostId",
                schema: "seo",
                table: "post_pages",
                columns: new[] { "TenantId", "PostId" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_TenantId",
                schema: "seo",
                table: "posts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_posts_TenantId_PostId",
                schema: "seo",
                table: "posts",
                columns: new[] { "TenantId", "PostId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_posts_TenantId_PublicId",
                schema: "seo",
                table: "posts",
                columns: new[] { "TenantId", "PublicId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cornerstones",
                schema: "seo");

            migrationBuilder.DropTable(
                name: "links",
                schema: "seo");

            migrationBuilder.DropTable(
                name: "post_concepts",
                schema: "seo");

            migrationBuilder.DropTable(
                name: "post_pages",
                schema: "seo");

            migrationBuilder.DropTable(
                name: "posts",
                schema: "seo");
        }
    }
}
