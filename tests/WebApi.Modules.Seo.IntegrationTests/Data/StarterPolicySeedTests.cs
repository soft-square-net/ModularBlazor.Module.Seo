using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;

/// <summary>
/// The starter policy saved as version 1 when the module is activated for a tenant: the real tenant initializer, in
/// tenant scopes as the host makes them (<c>CreateTenantScope</c>), over the real DbContext.
/// </summary>
public sealed class StarterPolicySeedTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private readonly SeoDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TenantInfo Tenant(string id) => new(id, id, TenantStatus.Active, [], "", "");

    /// <summary>The module's container as far as the initializer needs it; <paramref name="policies"/> replaces the repository.</summary>
    private ServiceProvider Module(IRepository<SeoPolicy>? policies = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopeTenant>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<ScopeTenant>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<ScopeTenant>());
        services.AddScoped(sp => _database.For(sp.GetRequiredService<ITenantContext>()));
        if (policies is null) services.AddScoped<IRepository<SeoPolicy>>(sp => new EfRepository<SeoPolicy>(sp.GetRequiredService<SeoDbContext>()));
        else services.AddSingleton(policies);
        services.AddSingleton<IRuleCatalog, BuiltInRuleCatalog>();
        services.AddScoped<IIntegrationEvents>(sp => new IntegrationEvents<SeoDbContext>(sp.GetRequiredService<SeoDbContext>(),
            new IntegrationEventContext(), new IntegrationEventsSettings<SeoDbContext>(new IntegrationEventsOptions { Source = "seo" })));
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services.AddScoped<StarterPolicySeeder>();
        services.AddScoped<IPolicyHistory>(sp => new PolicyHistory(sp.GetRequiredService<SeoDbContext>()));
        services.AddScoped<StarterPolicyUpgrader>();
        services.AddScoped<LinkingPolicyUpgrader>();
        services.AddScoped<SitePolicyUpgrader>();
        return services.BuildServiceProvider();
    }

    private static Task InitializeAsync(IServiceProvider module, string tenant) =>
        new StarterPolicyInitializer(module, NullLogger<StarterPolicyInitializer>.Instance).InitializeAsync(Tenant(tenant), Ct);

    [Fact]
    public async Task Activation_saves_the_starter_policy_as_version_1_and_announces_it()
    {
        await using var module = Module();

        await InitializeAsync(module, "acme");

        await using var context = _database.For("acme");
        var policy = await context.Policies.SingleAsync(Ct);
        policy.Version.ShouldBe(1);
        policy.UpdatedBy.ShouldBe(SeoPolicy.StarterActor);
        PolicyJson.Write(policy.Read()).ShouldBe(PolicyJson.Write(StarterPolicy.Create()));
        var version = await context.PolicyVersions.SingleAsync(Ct);
        version.Number.ShouldBe(1);
        version.Comment.ShouldBe(StarterPolicySeeder.Comment);
        version.SavedAt.ShouldBe(Now);

        var message = (await context.Set<OutboxMessage>().ToListAsync(Ct)).ShouldHaveSingleItem();
        message.Type.ShouldBe(SeoEvents.PolicyChanged);
        var changed = IntegrationEnvelope.Parse(message.Envelope).DataAs<PolicyChanged>();
        changed.Version.ShouldBe(1);
        changed.ChangedBy.ShouldBe(SeoPolicy.StarterActor);
        changed.Languages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Activating_again_leaves_the_policy_alone()
    {
        await using var module = Module();
        await InitializeAsync(module, "acme");
        await using (var context = _database.For("acme"))
        {
            var policy = await context.Policies.SingleAsync(Ct);
            policy.Save(1, StarterPolicy.Create() with { Rules = [new RuleSetting("image-alt", SeoLevel.Warning)] },
                RuleCatalog.Find, "editor", Now, "Mine");
            await context.SaveChangesAsync(Ct);
        }

        await InitializeAsync(module, "acme"); // the module reloads, or the tenant is re-activated

        await using var check = _database.For("acme");
        (await check.Policies.SingleAsync(Ct)).Version.ShouldBe(2);
        (await check.PolicyVersions.CountAsync(Ct)).ShouldBe(2);
        (await check.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(1); // only the seed's; the edit above bypassed the handler
    }

    [Fact]
    public async Task Activation_gives_a_policy_seeded_before_3a_the_Arabic_limits_once()
    {
        await using (var context = _database.For("acme"))
        {
            var starter = StarterPolicy.Create();
            var before3a = starter with { Rules = [.. starter.Rules.Select(r => r.Rule == "description-length" ? r with { Overrides = null } : r)] };
            context.Add(SeoPolicy.Create(before3a, RuleCatalog.Find, SeoPolicy.StarterActor, Now, StarterPolicySeeder.Comment));
            await context.SaveChangesAsync(Ct);
        }
        await using var module = Module();

        await InitializeAsync(module, "acme");
        await InitializeAsync(module, "acme"); // again: nothing more

        await using var check = _database.For("acme");
        var policy = await check.Policies.SingleAsync(Ct);
        policy.Version.ShouldBe(2);
        PolicyJson.Write(policy.Read()).ShouldBe(PolicyJson.Write(StarterPolicy.Create()));
        (await check.PolicyVersions.SingleAsync(v => v.Number == 2, Ct)).Comment.ShouldBe(StarterPolicyUpgrader.Comment);
    }

    [Fact]
    public async Task Activation_gives_a_policy_saved_before_phase_2_the_keyword_link_settings_once()
    {
        await using (var context = _database.For("acme"))
        {
            context.Add(SeoPolicy.Create(StarterPolicy.Create() with { Linking = null }, RuleCatalog.Find, SeoPolicy.StarterActor, Now, StarterPolicySeeder.Comment));
            await context.SaveChangesAsync(Ct);
        }
        await using var module = Module();

        await InitializeAsync(module, "acme");
        await InitializeAsync(module, "acme"); // again: nothing more

        await using var check = _database.For("acme");
        var policy = await check.Policies.SingleAsync(Ct);
        policy.Version.ShouldBe(2);
        policy.Read().Linking.ShouldBe(LinkingSettings.Starter);
        (await check.PolicyVersions.SingleAsync(v => v.Number == 2, Ct)).Comment.ShouldBe(LinkingPolicyUpgrader.Comment);
    }

    [Fact]
    public async Task Each_tenant_gets_its_own_version_1()
    {
        await using var module = Module();

        await InitializeAsync(module, "acme");
        await InitializeAsync(module, "globex");

        await using var globex = _database.For("globex");
        (await globex.Policies.SingleAsync(Ct)).Version.ShouldBe(1);
        await using var acme = _database.For("acme");
        (await acme.PolicyVersions.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task When_another_replica_seeded_first_its_version_1_stands()
    {
        await using (var first = Module()) await InitializeAsync(first, "acme");
        // This replica looked before the other one saved, and its save is refused by the unique tenant index.
        var late = Substitute.For<IRepository<SeoPolicy>>();
        late.AnyAsync(Arg.Any<Ardalis.Specification.ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>()).Returns(false);
        late.AddAsync(Arg.Any<SeoPolicy>(), Arg.Any<CancellationToken>()).ThrowsAsync(new DbUpdateException("duplicate"));
        await using var second = Module(late);

        await InitializeAsync(second, "acme");

        await using var context = _database.For("acme");
        (await context.Policies.SingleAsync(Ct)).Version.ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_save_without_a_policy_fails_the_initialization()
    {
        var broken = Substitute.For<IRepository<SeoPolicy>>();
        broken.AnyAsync(Arg.Any<Ardalis.Specification.ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>()).Returns(false);
        broken.AddAsync(Arg.Any<SeoPolicy>(), Arg.Any<CancellationToken>()).ThrowsAsync(new DbUpdateException("disk full"));
        await using var module = Module(broken);

        // The host logs it and retries on the tenant's next request.
        await Should.ThrowAsync<DbUpdateException>(() => InitializeAsync(module, "acme"));
    }

    /// <summary>The tenant of a scope, as the host's scope initializer sets it.</summary>
    private sealed class ScopeTenant : ITenantContext, ITenantScopeInitializer
    {
        public TenantInfo? Tenant { get; private set; }
        public string? ResolvedBy { get; private set; }

        public void Use(TenantInfo tenant, string resolvedBy)
        {
            Tenant = tenant;
            ResolvedBy = resolvedBy;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
