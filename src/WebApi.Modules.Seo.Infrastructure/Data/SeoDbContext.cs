using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Core.Site;
using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "seo" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// <para><see cref="UsesIntegrationEvents"/> maps the platform's integration outbox and inbox (tables
/// <c>integration_outbox</c> and <c>integration_inbox</c> in this schema; migration <c>IntegrationEvents</c>). A module
/// that neither publishes nor subscribes removes the override, that migration and <c>AddIntegrationEvents</c>.</para>
/// </summary>
public sealed class SeoDbContext(DbContextOptions<SeoDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "seo";

    protected override bool UsesIntegrationEvents => true;

    public DbSet<SeoPolicy> Policies => Set<SeoPolicy>();

    public DbSet<PolicyVersion> PolicyVersions => Set<PolicyVersion>();

    /// <summary>The index of published posts, their pages and concepts (wave 6c, from Content's events).</summary>
    public DbSet<IndexedPost> IndexedPosts => Set<IndexedPost>();

    public DbSet<IndexedPage> IndexedPages => Set<IndexedPage>();

    public DbSet<IndexedConcept> IndexedConcepts => Set<IndexedConcept>();

    /// <summary>The link graph.</summary>
    public DbSet<PostLink> Links => Set<PostLink>();

    public DbSet<Cornerstone> Cornerstones => Set<Cornerstone>();

    /// <summary>The keyword suggestions, as the sources last answered, and what editors dismissed (wave 7b).</summary>
    public DbSet<StoredSuggestions> Suggestions => Set<StoredSuggestions>();

    public DbSet<DismissedSuggestion> DismissedSuggestions => Set<DismissedSuggestion>();

    /// <summary>The site's manual redirects (phase 3).</summary>
    public DbSet<Redirect> Redirects => Set<Redirect>();

    /// <summary>What search engines are told when a post changes: the tenant's settings, and the queue and log of notifications.</summary>
    public DbSet<NotifySettings> NotifySettings => Set<NotifySettings>();

    public DbSet<NotifyBatch> NotifyLog => Set<NotifyBatch>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        // Oracle maps an unbounded string to NVARCHAR2(2000). A policy is longer (the starter policy alone is a few
        // thousand characters), and so can be an event in the platform's outbox, which the platform leaves unbounded.
        if (Database.ProviderName == "Oracle.EntityFrameworkCore")
        {
            modelBuilder.Entity<SeoPolicy>().Property(p => p.Document).HasColumnType("NCLOB");
            modelBuilder.Entity<PolicyVersion>().Property(v => v.Document).HasColumnType("NCLOB");
            modelBuilder.Entity<OutboxMessage>().Property(m => m.Envelope).HasColumnType("NCLOB");
            modelBuilder.Entity<StoredSuggestions>().Property(s => s.Answers).HasColumnType("NCLOB");
            modelBuilder.Entity<NotifyBatch>().Property(b => b.Updated).HasColumnType("NCLOB");
            modelBuilder.Entity<NotifyBatch>().Property(b => b.Deleted).HasColumnType("NCLOB");
        }
    }
}
