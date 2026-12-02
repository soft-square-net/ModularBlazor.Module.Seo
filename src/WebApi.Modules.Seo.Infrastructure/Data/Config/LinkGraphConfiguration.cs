using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Config;

/// <summary><c>posts</c>: the index of published posts, one row per post (Content's id).</summary>
public sealed class IndexedPostConfiguration : IEntityTypeConfiguration<IndexedPost>
{
    public void Configure(EntityTypeBuilder<IndexedPost> post)
    {
        post.ToTable("posts");
        post.HasIndex(p => new { p.TenantId, p.PostId }).IsUnique();
        post.HasIndex(p => new { p.TenantId, p.PublicId });
        post.Property(p => p.PublicId).HasMaxLength(IndexedPost.PublicIdMaxLength).IsRequired();
        post.Property(p => p.PostKind).HasMaxLength(IndexedPost.KindMaxLength);
        post.Property(p => p.Title).HasMaxLength(IndexedPost.TitleMaxLength);
        post.Property(p => p.Section).HasMaxLength(IndexedPost.SectionMaxLength);
    }
}

/// <summary><c>post_pages</c>: each published post's page per language (address and title).</summary>
public sealed class IndexedPageConfiguration : IEntityTypeConfiguration<IndexedPage>
{
    public void Configure(EntityTypeBuilder<IndexedPage> page)
    {
        page.ToTable("post_pages");
        page.HasIndex(p => new { p.TenantId, p.PostId });
        page.HasIndex(p => new { p.TenantId, p.Path });
        page.Property(p => p.Culture).HasMaxLength(IndexedPage.CultureMaxLength);
        page.Property(p => p.Path).HasMaxLength(IndexedPage.PathMaxLength).IsRequired();
        page.Property(p => p.Title).HasMaxLength(IndexedPost.TitleMaxLength);
    }
}

/// <summary><c>post_concepts</c>: the concepts each published post names (design.md, "Data").</summary>
public sealed class IndexedConceptConfiguration : IEntityTypeConfiguration<IndexedConcept>
{
    public void Configure(EntityTypeBuilder<IndexedConcept> concept)
    {
        concept.ToTable("post_concepts");
        concept.HasIndex(c => new { c.TenantId, c.ConceptId });
        concept.HasIndex(c => new { c.TenantId, c.PostId });
        concept.Property(c => c.ConceptId).HasMaxLength(IndexedConcept.ConceptIdMaxLength).IsRequired();
        concept.Property(c => c.From).HasMaxLength(IndexedConcept.FromMaxLength);
    }
}

/// <summary><c>links</c>: the link graph (design.md, "Data").</summary>
public sealed class PostLinkConfiguration : IEntityTypeConfiguration<PostLink>
{
    public void Configure(EntityTypeBuilder<PostLink> link)
    {
        link.ToTable("links");
        link.HasIndex(l => new { l.TenantId, l.PostId });
        link.HasIndex(l => new { l.TenantId, l.TargetPostId });
        link.HasIndex(l => new { l.TenantId, l.Path });
        link.Ignore(l => l.Internal);
        link.Property(l => l.Culture).HasMaxLength(IndexedPage.CultureMaxLength);
        link.Property(l => l.Href).HasMaxLength(PostLink.HrefMaxLength).IsRequired();
        link.Property(l => l.Path).HasMaxLength(IndexedPage.PathMaxLength);
        link.Property(l => l.Anchor).HasMaxLength(PostLink.AnchorMaxLength);
        link.Property(l => l.ConceptId).HasMaxLength(IndexedConcept.ConceptIdMaxLength);
        link.Property(l => l.Rel).HasMaxLength(PostLink.RelMaxLength);
        link.Property(l => l.Status).HasMaxLength(PostLink.StatusMaxLength);
    }
}

/// <summary><c>cornerstones</c>: the tenant's cornerstone posts, one row per post.</summary>
public sealed class CornerstoneConfiguration : IEntityTypeConfiguration<Cornerstone>
{
    public void Configure(EntityTypeBuilder<Cornerstone> cornerstone)
    {
        cornerstone.ToTable("cornerstones");
        cornerstone.HasIndex(c => new { c.TenantId, c.PostId }).IsUnique();
        cornerstone.Property(c => c.Source).HasMaxLength(16).IsRequired();
        cornerstone.Property(c => c.MarkedBy).HasMaxLength(DataSchemaConstants.UserIdLength).IsRequired();
        cornerstone.Property(c => c.Note).HasMaxLength(Cornerstone.NoteMaxLength);
    }
}
