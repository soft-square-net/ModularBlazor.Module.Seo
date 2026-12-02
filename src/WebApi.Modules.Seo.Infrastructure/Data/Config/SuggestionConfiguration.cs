using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Config;

/// <summary><c>suggestions</c>: each post language's keyword suggestions, as the sources last answered (design.md, "Data").</summary>
public sealed class StoredSuggestionsConfiguration : IEntityTypeConfiguration<StoredSuggestions>
{
    public void Configure(EntityTypeBuilder<StoredSuggestions> stored)
    {
        stored.ToTable("suggestions");
        stored.HasIndex(s => new { s.TenantId, s.PostId, s.Culture, s.Language }).IsUnique();
        stored.Property(s => s.Culture).HasMaxLength(StoredSuggestions.CultureMaxLength).IsRequired();
        stored.Property(s => s.Language).HasMaxLength(StoredSuggestions.LanguageMaxLength).IsRequired();
        stored.Property(s => s.Answers).IsRequired();
    }
}

/// <summary><c>suggestion_dismissals</c>: what editors dismissed, per post.</summary>
public sealed class DismissedSuggestionConfiguration : IEntityTypeConfiguration<DismissedSuggestion>
{
    public void Configure(EntityTypeBuilder<DismissedSuggestion> dismissed)
    {
        dismissed.ToTable("suggestion_dismissals");
        dismissed.HasIndex(d => new { d.TenantId, d.PostId, d.Key }).IsUnique();
        dismissed.Property(d => d.Key).HasMaxLength(DismissedSuggestion.KeyMaxLength).IsRequired();
        dismissed.Property(d => d.DismissedBy).HasMaxLength(DataSchemaConstants.UserIdLength).IsRequired();
    }
}
