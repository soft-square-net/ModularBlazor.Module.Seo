using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Config;

/// <summary>
/// <c>policies</c>: one row per tenant, the current version. <c>policy_versions</c>: every saved version, written once.
/// The policy itself is JSON text (unbounded: <c>text</c>, <c>nvarchar(max)</c>, <c>longtext</c>, <c>NCLOB</c>); it is
/// read and written whole, never queried inside.
/// </summary>
public sealed class PolicyConfiguration : IEntityTypeConfiguration<SeoPolicy>
{
    public void Configure(EntityTypeBuilder<SeoPolicy> policy)
    {
        policy.ToTable("policies");
        // One policy per tenant: two first saves racing each other cannot both insert.
        policy.HasIndex(p => p.TenantId).IsUnique();
        policy.Property(p => p.Version).IsConcurrencyToken();
        policy.Property(p => p.Document).IsRequired();
        policy.Property(p => p.UpdatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        policy.Ignore(p => p.Versions);
        policy.HasMany<PolicyVersion>("_versions").WithOne().HasForeignKey(v => v.PolicyId).OnDelete(DeleteBehavior.Cascade);
        policy.Navigation("_versions").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class PolicyVersionConfiguration : IEntityTypeConfiguration<PolicyVersion>
{
    public void Configure(EntityTypeBuilder<PolicyVersion> version)
    {
        version.ToTable("policy_versions");
        version.HasIndex(v => new { v.TenantId, v.Number }).IsUnique();
        version.Property(v => v.Document).IsRequired();
        version.Property(v => v.SavedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        version.Property(v => v.Comment).HasMaxLength(SeoPolicy.CommentMaxLength);
    }
}

/// <summary>Column sizes shared by the mappings.</summary>
public static class DataSchemaConstants
{
    /// <summary>A user id (the token's <c>sub</c>).</summary>
    public const int UserIdLength = 128;
}
