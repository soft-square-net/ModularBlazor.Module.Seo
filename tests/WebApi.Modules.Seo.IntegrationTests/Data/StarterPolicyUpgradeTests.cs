using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;

/// <summary>
/// A policy seeded before wave 3a gets the Arabic description limits as its next version, keeping what the tenant set,
/// once: <see cref="StarterPolicyUpgrader"/> over the real DbContext and history.
/// </summary>
public sealed class StarterPolicyUpgradeTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly IRuleCatalog Catalog = new BuiltInRuleCatalog();

    private readonly SeoDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The starter policy as wave 2c seeded it: description-length without language overrides.</summary>
    private static PolicyDocument Before3a(RuleOverride? own = null)
    {
        var starter = StarterPolicy.Create();
        return starter with
        {
            Rules = [.. starter.Rules.Select(r => r.Rule == "description-length" ? r with { Overrides = own is null ? null : [own] } : r)]
        };
    }

    private async Task StoreAsync(params (PolicyDocument Policy, string By, string? Comment)[] versions)
    {
        await using var context = _database.For("acme");
        var policy = SeoPolicy.Create(versions[0].Policy, RuleCatalog.Find, versions[0].By, Now, versions[0].Comment);
        context.Add(policy);
        await context.SaveChangesAsync(Ct);
        foreach (var (next, by, comment) in versions.Skip(1))
        {
            policy.Save(policy.Version, next, RuleCatalog.Find, by, Now, comment);
            await context.SaveChangesAsync(Ct);
        }
    }

    private async Task<int?> UpgradeAsync()
    {
        await using var context = _database.For("acme");
        var events = new IntegrationEvents<SeoDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<SeoDbContext>(new IntegrationEventsOptions { Source = "seo" }));
        var upgrader = new StarterPolicyUpgrader(new EfRepository<SeoPolicy>(context), new PolicyHistory(context), Catalog, events, TimeProvider.System);
        return await upgrader.UpgradeAsync(Ct);
    }

    private async Task<(SeoPolicy Policy, List<PolicyVersion> Versions, List<OutboxMessage> Outbox)> StoredAsync()
    {
        await using var context = _database.For("acme");
        return (await context.Policies.AsNoTracking().SingleAsync(Ct),
            await context.PolicyVersions.AsNoTracking().OrderBy(v => v.Number).ToListAsync(Ct),
            await context.Set<OutboxMessage>().AsNoTracking().ToListAsync(Ct));
    }

    private static RuleSetting Description(PolicyDocument policy) => policy.Rules.Single(r => r.Rule == "description-length");

    private static RuleOverride Arabic(PolicyDocument policy) => Description(policy).Overrides!.Single(o => o.Language == "ar" && o.PostKind is null);

    [Fact]
    public async Task A_policy_seeded_before_3a_gets_the_Arabic_limits_as_its_next_version()
    {
        var mine = Before3a() with { Rules = [.. Before3a().Rules.Select(r => r.Rule == "image-alt" ? r with { Level = SeoLevel.Warning } : r)] };
        await StoreAsync((Before3a(), SeoPolicy.StarterActor, StarterPolicySeeder.Comment), (mine, "editor", "Mine"));

        (await UpgradeAsync()).ShouldBe(3);

        var (policy, versions, outbox) = await StoredAsync();
        policy.Version.ShouldBe(3);
        var saved = versions[^1];
        saved.SavedBy.ShouldBe(SeoPolicy.StarterActor);
        saved.Comment.ShouldBe(StarterPolicyUpgrader.Comment);
        var document = saved.Read();
        Arabic(document).Limits.ShouldBe(new Dictionary<string, int> { ["minChars"] = 60, ["maxChars"] = 200 });
        Description(document).Limits.ShouldBe(Description(mine).Limits); // the rule's own limits as they were
        document.Rules.Single(r => r.Rule == "image-alt").Level.ShouldBe(SeoLevel.Warning); // the tenant's change stays
        PolicyJson.Write(document with { Rules = [.. document.Rules.Where(r => r.Rule != "description-length")] })
            .ShouldBe(PolicyJson.Write(mine with { Rules = [.. mine.Rules.Where(r => r.Rule != "description-length")] }));

        var changed = IntegrationEnvelope.Parse(outbox.ShouldHaveSingleItem().Envelope).DataAs<PolicyChanged>();
        changed.Version.ShouldBe(3);
        changed.ChangedBy.ShouldBe(SeoPolicy.StarterActor);
    }

    [Fact]
    public async Task A_limit_the_tenant_set_for_Arabic_is_kept_and_only_the_missing_one_is_added()
    {
        var own = new RuleOverride(Language: "ar", Level: SeoLevel.Blocks, Limits: new Dictionary<string, int> { ["maxChars"] = 180 });
        await StoreAsync((Before3a(own), SeoPolicy.StarterActor, StarterPolicySeeder.Comment));

        (await UpgradeAsync()).ShouldBe(2);

        var arabic = Arabic((await StoredAsync()).Versions[^1].Read());
        arabic.Level.ShouldBe(SeoLevel.Blocks);
        arabic.Limits.ShouldBe(new Dictionary<string, int> { ["maxChars"] = 180, ["minChars"] = 60 }, ignoreOrder: true);
    }

    [Fact]
    public async Task A_tenant_that_set_both_Arabic_limits_is_left_alone()
    {
        var own = new RuleOverride(Language: "ar", Limits: new Dictionary<string, int> { ["minChars"] = 40, ["maxChars"] = 170 });
        await StoreAsync((Before3a(own), SeoPolicy.StarterActor, StarterPolicySeeder.Comment));

        (await UpgradeAsync()).ShouldBeNull();

        (await StoredAsync()).Policy.Version.ShouldBe(1);
    }

    [Fact]
    public async Task A_policy_seeded_with_the_limits_is_left_alone_even_after_the_tenant_removes_them()
    {
        await StoreAsync((StarterPolicy.Create(), SeoPolicy.StarterActor, StarterPolicySeeder.Comment), (Before3a(), "editor", "No Arabic limits"));

        (await UpgradeAsync()).ShouldBeNull();

        (await StoredAsync()).Policy.Version.ShouldBe(2);
    }

    [Fact]
    public async Task It_runs_once_so_removing_the_limits_afterwards_stays()
    {
        await StoreAsync((Before3a(), SeoPolicy.StarterActor, StarterPolicySeeder.Comment));
        (await UpgradeAsync()).ShouldBe(2);
        await using (var context = _database.For("acme"))
        {
            var policy = await context.Policies.SingleAsync(Ct);
            policy.Save(2, Before3a(), RuleCatalog.Find, "editor", Now, "No Arabic limits");
            await context.SaveChangesAsync(Ct);
        }

        (await UpgradeAsync()).ShouldBeNull();

        (await StoredAsync()).Policy.Version.ShouldBe(3);
    }

    [Fact]
    public async Task A_policy_without_the_rule_is_left_alone()
    {
        var without = Before3a() with { Rules = [.. Before3a().Rules.Where(r => r.Rule != "description-length")] };
        await StoreAsync((without, SeoPolicy.StarterActor, StarterPolicySeeder.Comment));

        (await UpgradeAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task No_policy_is_nothing_to_upgrade()
    {
        (await UpgradeAsync()).ShouldBeNull();
    }
}
