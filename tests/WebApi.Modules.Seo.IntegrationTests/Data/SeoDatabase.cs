using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;

/// <summary>
/// One in-memory SQLite database with the module's model (EnsureCreated, not the per-provider migrations: those are
/// checked with <c>dotnet ef migrations has-pending-model-changes</c>). Each <see cref="For"/> call is a new context,
/// as a new request would get, for the given tenant.
/// </summary>
public sealed class SeoDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<SeoDbContext> _options;

    public SeoDatabase()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<SeoDbContext>().UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, SqliteDates>().Options;
        using var context = For("acme");
        context.Database.EnsureCreated();
    }

    public SeoDbContext For(string? tenantId) => new(_options, new TestTenant(tenantId));

    /// <summary>A context for whatever tenant <paramref name="tenant"/> names (a tenant scope's context).</summary>
    public SeoDbContext For(ITenantContext tenant) => new(_options, tenant);

    public void Dispose() => _connection.Dispose();

    /// <summary>SQLite cannot order by <see cref="DateTimeOffset"/> kept as text; the real providers can. Kept as numbers here.</summary>
    private sealed class SqliteDates(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
                if (property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?))
                    property.SetValueConverter(new DateTimeOffsetToBinaryConverter());
        }
    }

    private sealed class TestTenant(string? id) : ITenantContext
    {
        public TenantInfo? Tenant { get; } = id is null ? null : new TenantInfo(id, id, TenantStatus.Active, [], "", "");
        public string? ResolvedBy => "test";
    }
}
