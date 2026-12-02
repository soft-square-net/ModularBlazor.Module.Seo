using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;

/// <summary>Saving and reading the policy through the real DbContext: versions, history, tenants, the outbox, races.</summary>
public sealed class PolicyPersistenceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly IRuleCatalog Catalog = new BuiltInRuleCatalog();

    private readonly SeoDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PolicyDocument Policy(string headline = "blocks", string? profileName = null)
    {
        var starter = StarterPolicy.Create();
        var level = Enum.Parse<SeoLevel>(headline, ignoreCase: true);
        return starter with
        {
            Rules = [.. starter.Rules.Select(r => r.Rule == "headline-required" ? r with { Level = level } : r)],
            Profiles = profileName is null
                ? new Dictionary<string, PublicationProfile>()
                : new Dictionary<string, PublicationProfile> { ["ar"] = new(Name: profileName, PrimaryHost: "www.example.com") }
        };
    }

    /// <summary>Saves through the handler, in its own context (one request), as <paramref name="user"/>.</summary>
    private async Task<Result<PolicyDto>> SaveAsync(int basedOn, PolicyDocument policy, string tenant = "acme", string user = "editor",
        string? comment = null)
    {
        await using var context = _database.For(tenant);
        return await Handler(context, user).Handle(new SavePolicyCommand(basedOn, policy, comment), Ct);
    }

    private static SavePolicyHandler Handler(SeoDbContext context, string user)
    {
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns(user);
        var events = new IntegrationEvents<SeoDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<SeoDbContext>(new IntegrationEventsOptions { Source = "seo" }));
        return new SavePolicyHandler(new EfRepository<SeoPolicy>(context), Catalog, access, events, new FixedClock(Now));
    }

    private async Task<PolicySnapshot> CurrentAsync(string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        return await new PolicyReader(new EfRepository<SeoPolicy>(context), Catalog).CurrentAsync(Ct);
    }

    [Fact]
    public async Task Each_save_is_a_version_and_the_history_keeps_them_all()
    {
        (await SaveAsync(0, Policy(profileName: "الجريدة"), comment: "First")).IsSuccess.ShouldBeTrue();
        (await SaveAsync(1, Policy("warning", "الجريدة اليومية"), user: "chief")).IsSuccess.ShouldBeTrue();

        var current = await CurrentAsync();
        current.Version.ShouldBe(2);
        current.IsStarter.ShouldBeFalse();
        current.SavedBy.ShouldBe("chief");
        current.Policy.Rules.Single(r => r.Rule == "headline-required").Level.ShouldBe(SeoLevel.Warning);
        current.Policy.Profiles["ar"].Name.ShouldBe("الجريدة اليومية");

        await using var context = _database.For("acme");
        var history = new PolicyHistory(context);
        var page = await history.ListAsync(1, 20, Ct);
        page.Total.ShouldBe(2);
        page.Items.Select(v => (v.Version, v.SavedBy, v.Comment)).ShouldBe([(2, "chief", null), (1, "editor", "First")]);
        (await history.ListAsync(2, 1, Ct)).Items.ShouldHaveSingleItem().Version.ShouldBe(1);

        var first = (await history.GetAsync(1, Ct)).ShouldNotBeNull();
        first.Policy.Rules.Single(r => r.Rule == "headline-required").Level.ShouldBe(SeoLevel.Blocks);
        first.Policy.Profiles["ar"].Name.ShouldBe("الجريدة");
        first.SavedAt.ShouldBe(Now);
        (await history.GetAsync(3, Ct)).ShouldBeNull();
        (await context.Policies.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_tenant_sees_only_its_own_policy()
    {
        await SaveAsync(0, Policy(profileName: "Acme Daily"));

        var other = await CurrentAsync("globex");
        other.Version.ShouldBe(0);
        other.IsStarter.ShouldBeTrue();
        await using var context = _database.For("globex");
        (await new PolicyHistory(context).ListAsync(1, 20, Ct)).Total.ShouldBe(0);

        // Globex starts its own history at version 1.
        (await SaveAsync(0, Policy(), tenant: "globex")).Value.Version.ShouldBe(1);
        (await CurrentAsync()).Policy.Profiles["ar"].Name.ShouldBe("Acme Daily");
    }

    [Fact]
    public async Task Each_save_announces_its_version_in_the_outbox_of_the_same_save()
    {
        await SaveAsync(0, Policy(profileName: "Daily"));
        await SaveAsync(1, Policy("off"));

        await using var context = _database.For("acme");
        var messages = await context.Set<OutboxMessage>().ToListAsync(Ct);
        messages.Count.ShouldBe(2);
        messages.ShouldAllBe(m => m.Type == SeoEvents.PolicyChanged && m.TenantId == "acme");
        var changes = messages.Select(m => IntegrationEnvelope.Parse(m.Envelope)).ToList();
        changes.ShouldAllBe(e => e.Source == "seo" && e.Subject == SeoEvents.PolicySubject);
        var versions = changes.Select(e => e.DataAs<PolicyChanged>()).OrderBy(e => e.Version).ToList();
        versions.Select(e => e.Version).ShouldBe([1, 2]);
        versions[0].Languages.ShouldBe(["ar"]);
        versions[1].Languages.ShouldBeEmpty();
        versions.ShouldAllBe(e => e.ChangedBy == "editor");
    }

    [Fact]
    public async Task Two_saves_of_the_same_version_cannot_both_win()
    {
        await SaveAsync(0, Policy());
        await using var first = _database.For("acme");
        await using var second = _database.For("acme");
        var mine = await first.Policies.WithSpecification(new CurrentPolicySpec()).SingleAsync(Ct);
        var theirs = await second.Policies.WithSpecification(new CurrentPolicySpec()).SingleAsync(Ct);

        theirs.Save(1, Policy("warning"), RuleCatalog.Find, "chief", Now, null);
        await second.SaveChangesAsync(Ct);
        mine.Save(1, Policy("off"), RuleCatalog.Find, "editor", Now, null);

        await Should.ThrowAsync<DbUpdateException>(() => first.SaveChangesAsync(Ct));
        var current = await CurrentAsync();
        current.Version.ShouldBe(2);
        current.Policy.Rules.Single(r => r.Rule == "headline-required").Level.ShouldBe(SeoLevel.Warning);
    }

    [Fact]
    public async Task A_save_based_on_an_old_version_is_a_conflict_and_writes_nothing()
    {
        await SaveAsync(0, Policy());

        var stale = await SaveAsync(0, Policy("off"));

        stale.Status.ShouldBe(ResultStatus.Conflict);
        await using var context = _database.For("acme");
        (await context.PolicyVersions.CountAsync(Ct)).ShouldBe(1);
        (await context.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_large_policy_round_trips()
    {
        var profile = new PublicationProfile(
            Name: new string('ج', 200),
            SameAs: [.. Enumerable.Range(1, 20).Select(i => $"https://example.com/profiles/{i}/{new string('a', 80)}")],
            TrustPages: TrustPageKeys.All.ToDictionary(k => k, k => $"/about/{k}"));
        var policy = Policy() with { Profiles = new Dictionary<string, PublicationProfile> { ["ar"] = profile, ["en"] = profile } };

        (await SaveAsync(0, policy)).IsSuccess.ShouldBeTrue();

        var stored = (await CurrentAsync()).Policy;
        stored.Profiles["en"].SameAs!.Count.ShouldBe(20);
        stored.Profiles["ar"].TrustPages!.Count.ShouldBe(TrustPageKeys.All.Count);
        PolicyJson.Write(stored).Length.ShouldBeGreaterThan(4000);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
