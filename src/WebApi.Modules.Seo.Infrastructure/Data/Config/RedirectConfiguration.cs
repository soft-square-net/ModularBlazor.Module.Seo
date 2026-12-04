using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Seo.Core.Site;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Config;

/// <summary><c>redirects</c>: the site's manual redirects (phase 3), one per old address and tenant.</summary>
public sealed class RedirectConfiguration : IEntityTypeConfiguration<Redirect>
{
    public void Configure(EntityTypeBuilder<Redirect> redirect)
    {
        redirect.ToTable("redirects");
        redirect.HasIndex(r => new { r.TenantId, r.From }).IsUnique();
        redirect.Property(r => r.From).HasMaxLength(Redirect.FromMaxLength).IsRequired();
        redirect.Property(r => r.To).HasMaxLength(Redirect.ToMaxLength);
        redirect.Property(r => r.Note).HasMaxLength(Redirect.NoteMaxLength);
        redirect.Property(r => r.UpdatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
    }
}
