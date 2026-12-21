using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data.Config;

/// <summary><c>notify_settings</c>: the tenant's one row of notification settings. Secrets are vault references, never values.</summary>
public sealed class NotifySettingsConfiguration : IEntityTypeConfiguration<NotifySettings>
{
    public void Configure(EntityTypeBuilder<NotifySettings> settings)
    {
        settings.ToTable("notify_settings");
        settings.HasIndex(s => s.TenantId).IsUnique();
        settings.Property(s => s.SiteUrl).HasMaxLength(NotifySettings.UrlMaxLength);
        settings.Property(s => s.IndexNowEndpoint).HasMaxLength(NotifySettings.UrlMaxLength);
        settings.Property(s => s.SearchConsoleProperty).HasMaxLength(NotifySettings.UrlMaxLength);
        settings.Property(s => s.IndexNowKeyRef).HasMaxLength(NotifySettings.RefMaxLength);
        settings.Property(s => s.GoogleCredentialRef).HasMaxLength(NotifySettings.RefMaxLength);
        settings.Property(s => s.GoogleAccount).HasMaxLength(NotifySettings.UrlMaxLength);
        settings.Property(s => s.UpdatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
    }
}

/// <summary><c>notify_log</c>: the notifications, waiting and sent, with what the engines answered.</summary>
public sealed class NotifyBatchConfiguration : IEntityTypeConfiguration<NotifyBatch>
{
    public void Configure(EntityTypeBuilder<NotifyBatch> batch)
    {
        batch.ToTable("notify_log");
        batch.HasIndex(b => new { b.TenantId, b.State, b.DueAt });
        batch.HasIndex(b => new { b.TenantId, b.CreatedAt });
        batch.Property(b => b.Engine).HasMaxLength(40).IsRequired();
        batch.Property(b => b.Trigger).HasMaxLength(20).IsRequired();
        batch.Property(b => b.State).HasMaxLength(20).IsRequired();
        batch.Property(b => b.Reason).HasMaxLength(NotifyBatch.ReasonMaxLength);
        batch.Property(b => b.Answer).HasMaxLength(NotifyBatch.AnswerMaxLength);
        // The address lists are text of any length (up to NotifyBatch.MaxUrls addresses): unbounded, a large text column.
        batch.Property(b => b.Updated);
        batch.Property(b => b.Deleted);
        batch.Ignore(b => b.UpdatedUrls);
        batch.Ignore(b => b.DeletedUrls);
    }
}
