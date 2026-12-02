using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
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
/// A policy saved before phase 2 gets the keyword link settings as its next version, keeping everything the tenant
/// set, once: <see cref="LinkingPolicyUpgrader"/> over the real DbContext and history.
/// </summary>
public sealed class LinkingPolicyUpgradeTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly IRuleCatalog Catalog = new BuiltInRuleCatalog();

    private readonly SeoDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A policy as phase 1 saved it: no linking section.</summary>
    private static PolicyDocument BeforePhase2() => StarterPolicy.Create() with { Linking = null };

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
        var upgrader = new LinkingPolicyUpgrader(new EfRepository<SeoPolicy>(context), new PolicyHistory(context), Catalog, events, TimeProvider.System);
        return await upgrader.UpgradeAsync(Ct);
    }

    private async Task<(SeoPolicy Policy, List<PolicyVersion> Versions, List<OutboxMessage> Outbox)> StoredAsync()
    {
        await using var context = _database.For("acme");
        return (await context.Policies.AsNoTracking().SingleAsync(Ct),
            await context.PolicyVersions.AsNoTracking().OrderBy(v => v.Number).ToListAsync(Ct),
            await context.Set<OutboxMessage>().AsNoTracking().ToListAsync(Ct));
    }

    [Fact]
    public async Task A_policy_saved_before_phase_2_gets_the_starter_settings_as_its_next_version()
    {
        var mine = BeforePhase2() with
        {
            Rules = [.. BeforePhase2().Rules.Select(r => r.Rule == "image-alt" ? r with { Level = SeoLevel.Warning } : r)],
            Profiles = new Dictionary<string, PublicationProfile> { ["ar"] = new(Name: "اليومية", PrimaryHost: "ar.daily.com") }
        };
        await StoreAsync((BeforePhase2(), SeoPolicy.StarterActor, StarterPolicySeeder.Comment), (mine, "editor", "Mine"));

        (await UpgradeAsync()).ShouldBe(3);

        var (policy, versions, outbox) = await StoredAsync();
        policy.Version.ShouldBe(3);
        var saved = versions[^1];
        saved.SavedBy.ShouldBe(SeoPolicy.StarterActor);
        saved.Comment.ShouldBe(LinkingPolicyUpgrader.Comment);
        var document = saved.Read();
        document.Linking.ShouldBe(LinkingSettings.Starter);
        // Everything else as the tenant saved it.
        PolicyJson.Write(document with { Linking = null }).ShouldBe(PolicyJson.Write(versions[1].Read()));

        var changed = IntegrationEnvelope.Parse(outbox.ShouldHaveSingleItem().Envelope).DataAs<PolicyChanged>();
        changed.Version.ShouldBe(3);
        changed.ChangedBy.ShouldBe(SeoPolicy.StarterActor);
        changed.Languages.ShouldBe(["ar"]);
    }

    [Fact]
    public async Task Settings_the_tenant_saved_are_kept()
    {
        var own = new LinkingSettings(false, 3, null, "/tag");
        await StoreAsync((BeforePhase2(), SeoPolicy.StarterActor, StarterPolicySeeder.Comment), (BeforePhase2() with { Linking = own }, "editor", "Mine"));

        (await UpgradeAsync()).ShouldBeNull();

        var (policy, versions, _) = await StoredAsync();
        policy.Version.ShouldBe(2);
        versions[^1].Read().Linking.ShouldBe(own);
    }

    [Fact]
    public async Task A_policy_seeded_with_them_is_left_alone()
    {
        await StoreAsync((StarterPolicy.Create(), SeoPolicy.StarterActor, StarterPolicySeeder.Comment));

        (await UpgradeAsync()).ShouldBeNull();

        (await StoredAsync()).Policy.Version.ShouldBe(1);
    }

    [Fact]
    public async Task It_runs_once()
    {
        await StoreAsync((BeforePhase2(), SeoPolicy.StarterActor, StarterPolicySeeder.Comment));

        (await UpgradeAsync()).ShouldBe(2);
        (await UpgradeAsync()).ShouldBeNull();

        (await StoredAsync()).Policy.Version.ShouldBe(2);
    }

    [Fact]
    public async Task No_policy_is_nothing_to_upgrade()
    {
        (await UpgradeAsync()).ShouldBeNull();
    }
}
