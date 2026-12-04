using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.UseCases;

/// <summary>Reading, saving and resolving the policy through the handlers.</summary>
public class PolicyHandlerTests
{
    private readonly IRepository<SeoPolicy> _policies = Substitute.For<IRepository<SeoPolicy>>();
    private readonly IReadRepository<SeoPolicy> _reads = Substitute.For<IReadRepository<SeoPolicy>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly IPolicyHistory _history = Substitute.For<IPolicyHistory>();
    private readonly IRuleCatalog _catalog = new BuiltInRuleCatalog();
    private readonly TestClock _clock = new();
    private readonly ITenantContext _tenant = Substitute.For<ITenantContext>();

    public PolicyHandlerTests() => _access.UserId.Returns("user-1");

    private void Stored(SeoPolicy? policy)
    {
        _policies.FirstOrDefaultAsync(Arg.Any<ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>()).Returns(policy);
        _reads.FirstOrDefaultAsync(Arg.Any<ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>()).Returns(policy);
    }

    private SavePolicyHandler Save => new(_policies, _catalog, _access, _events, _clock);

    private PolicyReader Reader => new(_reads, _catalog);

    private static PolicyDocument Starter => StarterPolicy.Create();

    private static PolicyDocument WithProfiles(params string[] languages) =>
        Starter with { Profiles = languages.ToDictionary(l => l, l => new PublicationProfile(Name: "Daily " + l)) };

    [Fact]
    public async Task The_first_save_creates_version_1_and_announces_it()
    {
        Stored(null);

        var result = await Save.Handle(new SavePolicyCommand(0, WithProfiles("en", "ar"), "Start"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Version.ShouldBe(1);
        result.Value.IsStarter.ShouldBeFalse();
        result.Value.SavedBy.ShouldBe("user-1");
        result.Value.Comment.ShouldBe("Start");
        result.Value.NewRules.ShouldBeEmpty();
        await _policies.Received(1).AddAsync(Arg.Is<SeoPolicy>(p => p.Version == 1), Arg.Any<CancellationToken>());
        _events.Received(1).Publish(SeoEvents.PolicyChanged,
            Arg.Is<PolicyChanged>(e => e.Version == 1 && e.ChangedBy == "user-1" && e.At == TestClock.Start && e.Languages.SequenceEqual(new[] { "ar", "en" })),
            SeoEvents.PolicySubject);
    }

    [Fact]
    public async Task A_later_save_adds_a_version()
    {
        var policy = SeoPolicy.Create(Starter, RuleCatalog.Find, "user-2", TestClock.Start, null);
        Stored(policy);

        var result = await Save.Handle(new SavePolicyCommand(1, WithProfiles("ar"), null), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Version.ShouldBe(2);
        result.Value.Profiles.Keys.ShouldBe(["ar"]);
        policy.Version.ShouldBe(2);
        await _policies.Received(1).UpdateAsync(policy, Arg.Any<CancellationToken>());
        await _policies.DidNotReceive().AddAsync(Arg.Any<SeoPolicy>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_save_based_on_an_old_version_is_a_conflict()
    {
        Stored(SeoPolicy.Create(Starter, RuleCatalog.Find, "user-2", TestClock.Start, null));

        var result = await Save.Handle(new SavePolicyCommand(0, Starter, null), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(ResultStatus.Conflict);
        _events.DidNotReceiveWithAnyArgs().Publish(default!, default!, default!);
    }

    [Fact]
    public async Task An_invalid_policy_lists_every_problem_and_saves_nothing()
    {
        Stored(null);
        var bad = new PolicyDocument(
            [new RuleSetting("slug-length", SeoLevel.Warning, new Dictionary<string, int> { ["words"] = 3 }), new RuleSetting("Bad Key", SeoLevel.Off)],
            new Dictionary<string, PublicationProfile>());

        var result = await Save.Handle(new SavePolicyCommand(0, bad, null), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ValidationErrors.Count().ShouldBe(2);
        await _policies.DidNotReceiveWithAnyArgs().AddAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_long_comment_is_invalid()
    {
        Stored(null);

        var result = await Save.Handle(new SavePolicyCommand(0, Starter, new string('c', 501)), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task Saving_needs_a_signed_in_user()
    {
        _access.UserId.Returns((string?)null);

        var result = await Save.Handle(new SavePolicyCommand(0, Starter, null), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(ResultStatus.Unauthorized);
    }

    [Fact]
    public async Task A_tenant_without_a_policy_reads_the_starter_policy_as_version_0()
    {
        Stored(null);

        var result = await new GetPolicyHandler(Reader, _catalog).Handle(new GetPolicyQuery(), TestContext.Current.CancellationToken);

        result.Value.Version.ShouldBe(0);
        result.Value.IsStarter.ShouldBeTrue();
        result.Value.Rules.Count.ShouldBe(RuleCatalog.BuiltIn.Count);
        result.Value.NewRules.ShouldBeEmpty();
        result.Value.UnavailableRules.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rules_added_since_a_version_was_saved_show_at_their_starter_setting()
    {
        var old = new PolicyDocument([new RuleSetting("image-alt", SeoLevel.Warning), new RuleSetting("ai.readability", SeoLevel.Warning)],
            new Dictionary<string, PublicationProfile>());
        Stored(SeoPolicy.Create(old, RuleCatalog.Find, "user-2", TestClock.Start, null));

        var policy = (await new GetPolicyHandler(Reader, _catalog).Handle(new GetPolicyQuery(), default)).Value;

        policy.Version.ShouldBe(1);
        policy.Rules.Count.ShouldBe(RuleCatalog.BuiltIn.Count + 1);
        policy.Rules.Single(r => r.Rule == "image-alt").Level.ShouldBe(SeoLevel.Warning);
        policy.Rules.Single(r => r.Rule == "headline-required").Level.ShouldBe(SeoLevel.Blocks);
        policy.NewRules.Count.ShouldBe(RuleCatalog.BuiltIn.Count - 1);
        policy.NewRules.ShouldNotContain("image-alt");
        policy.UnavailableRules.ShouldBe(["ai.readability"]);
    }

    [Fact]
    public async Task Resolving_gives_the_rules_and_the_profile_for_a_kind_and_language()
    {
        Stored(SeoPolicy.Create(WithProfiles("ar"), RuleCatalog.Find, "user-2", TestClock.Start, null));
        var handler = new ResolvePolicyHandler(Reader, _catalog, _tenant);

        var arabic = (await handler.Handle(new ResolvePolicyQuery("POST.News", "AR"), default)).Value;
        arabic.Version.ShouldBe(1);
        arabic.PostKind.ShouldBe("post.news");
        arabic.Language.ShouldBe("ar");
        arabic.Profile!.Name.ShouldBe("Daily ar");
        arabic.Rules.Single(r => r.Rule == "body-min-words").Limits["words"].ShouldBe(150);

        (await handler.Handle(new ResolvePolicyQuery("post.news", "en"), default)).Value.Profile.ShouldBeNull();
        (await handler.Handle(new ResolvePolicyQuery("not a kind", null), default)).Status.ShouldBe(ResultStatus.Invalid);
        (await handler.Handle(new ResolvePolicyQuery(null, "english"), default)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task Resolving_gives_the_keyword_link_settings()
    {
        var linking = new LinkingSettings(true, 4, "nofollow", "/tag");
        Stored(SeoPolicy.Create(Starter with { Linking = linking }, RuleCatalog.Find, "user-2", TestClock.Start, null));
        var resolved = (await new ResolvePolicyHandler(Reader, _catalog, _tenant).Handle(new ResolvePolicyQuery("post.news", "ar"), TestContext.Current.CancellationToken)).Value;
        resolved.Linking.ShouldBe(linking);
    }

    [Fact]
    public async Task A_version_without_keyword_link_settings_resolves_the_starter_ones()
    {
        Stored(null);
        var resolved = (await new ResolvePolicyHandler(Reader, _catalog, _tenant).Handle(new ResolvePolicyQuery(null, null), TestContext.Current.CancellationToken)).Value;
        resolved.Linking.ShouldBe(LinkingSettings.Starter);
        resolved.SiteHost.ShouldBeNull();
    }

    private static PolicyDocument Hosts(params (string Language, string? Host)[] profiles) =>
        Starter with { Profiles = profiles.ToDictionary(p => p.Language, p => new PublicationProfile(Name: "Daily", PrimaryHost: p.Host)) };

    private static TenantInfo Tenant(params string[] hosts) => new("acme", "Acme", TenantStatus.Active, hosts, "", "");

    [Fact]
    public void The_publications_primary_host_comes_after_the_languages_own_and_before_other_languages()
    {
        var policy = Hosts(("en", null), ("ar", "ar.daily.com")) with { Publication = new PublicationSettings(false, "www.daily.com") };

        ResolvePolicyHandler.SiteHost(policy, "ar", Tenant("acme.localhost")).ShouldBe("ar.daily.com");
        ResolvePolicyHandler.SiteHost(policy, "en", Tenant("acme.localhost")).ShouldBe("www.daily.com");
        ResolvePolicyHandler.SiteHost(policy, null, Tenant("acme.localhost")).ShouldBe("www.daily.com");
    }

    [Fact]
    public async Task A_save_without_site_settings_or_AMP_keeps_the_current_versions()
    {
        var site = new SiteSettings(new Dictionary<string, bool> { [CrawlerGroups.AiTraining] = true }, ThinTagThreshold: 5);
        var publication = new PublicationSettings(true, "www.daily.com");
        var policy = SeoPolicy.Create(Starter with { Site = site, Publication = publication }, RuleCatalog.Find, "user-2", TestClock.Start, null);
        Stored(policy);

        var result = await Save.Handle(new SavePolicyCommand(1, Starter with { Site = null, Publication = null }, null), TestContext.Current.CancellationToken);

        result.Value.Site.ShouldBe(site with { Groups = new Dictionary<string, bool> { [CrawlerGroups.AiTraining] = true } }, new SiteComparer());
        result.Value.Publication.ShouldBe(publication);
        result.Value.SiteIsNew.ShouldBeFalse();
        result.Value.Crawlers.ShouldBe(CrawlerCatalog.All);

        var changed = await Save.Handle(new SavePolicyCommand(2, Starter with { Site = null, Publication = new PublicationSettings(false, null) }, null),
            TestContext.Current.CancellationToken);
        changed.Value.Publication.Amp.ShouldBeFalse();
        changed.Value.Site.ThinTagThreshold.ShouldBe(5);
    }

    [Fact]
    public async Task A_version_saved_before_the_site_settings_is_shown_with_the_starter_ones()
    {
        Stored(SeoPolicy.Create(Starter with { Site = null, Publication = null }, RuleCatalog.Find, "user-2", TestClock.Start, null));

        var result = await new GetPolicyHandler(Reader, _catalog).Handle(new GetPolicyQuery(), TestContext.Current.CancellationToken);

        result.Value.SiteIsNew.ShouldBeTrue();
        result.Value.Site.ShouldBe(SiteSettings.Starter);
        result.Value.Publication.Amp.ShouldBeFalse();
    }

    /// <summary>Site settings compared by their JSON (records compare dictionaries by reference).</summary>
    private sealed class SiteComparer : IEqualityComparer<SiteSettings>
    {
        public bool Equals(SiteSettings? x, SiteSettings? y) =>
            System.Text.Json.JsonSerializer.Serialize(x, PolicyJson.Options) == System.Text.Json.JsonSerializer.Serialize(y, PolicyJson.Options);

        public int GetHashCode(SiteSettings obj) => 0;
    }

    [Fact]
    public void The_site_host_is_the_profiles_in_the_posts_language()
    {
        ResolvePolicyHandler.SiteHost(Hosts(("en", "www.daily.com"), ("ar", "ar.daily.com")), "ar", Tenant("acme.localhost")).ShouldBe("ar.daily.com");
        ResolvePolicyHandler.SiteHost(Hosts(("en", "WWW.Daily.com/")), "en", null).ShouldBe("www.daily.com");
    }

    [Fact]
    public void Without_one_in_the_language_the_site_host_is_another_languages()
    {
        ResolvePolicyHandler.SiteHost(Hosts(("fr", null), ("en", "www.daily.com"), ("de", "de.daily.com")), "fr", Tenant("acme.localhost"))
            .ShouldBe("de.daily.com"); // the first language with a host, by name
        ResolvePolicyHandler.SiteHost(Hosts(("en", "www.daily.com")), null, null).ShouldBe("www.daily.com");
    }

    [Fact]
    public void Without_a_profile_host_the_site_host_is_the_tenants()
    {
        ResolvePolicyHandler.SiteHost(Hosts(("ar", null)), "ar", Tenant("", "News.Acme.localhost", "acme.example")).ShouldBe("news.acme.localhost");
        ResolvePolicyHandler.SiteHost(Starter, "ar", Tenant()).ShouldBeNull();
        ResolvePolicyHandler.SiteHost(Starter, "ar", null).ShouldBeNull();
    }

    [Fact]
    public async Task Resolving_names_the_site_host()
    {
        _tenant.Tenant.Returns(Tenant("acme.localhost"));
        Stored(SeoPolicy.Create(WithProfiles("ar"), RuleCatalog.Find, "user-2", TestClock.Start, null));
        var resolved = (await new ResolvePolicyHandler(Reader, _catalog, _tenant).Handle(new ResolvePolicyQuery("post.news", "ar"), TestContext.Current.CancellationToken)).Value;
        resolved.SiteHost.ShouldBe("acme.localhost");
    }

    [Fact]
    public async Task A_save_without_keyword_link_settings_keeps_the_current_ones()
    {
        var linking = new LinkingSettings(false, 2, null, "/tag");
        var policy = SeoPolicy.Create(Starter with { Linking = linking }, RuleCatalog.Find, "user-2", TestClock.Start, null);
        Stored(policy);

        var result = await Save.Handle(new SavePolicyCommand(1, WithProfiles("en") with { Linking = null }, "Profile"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Linking.ShouldBe(linking);
        result.Value.LinkingIsNew.ShouldBeFalse();
        policy.Read().Linking.ShouldBe(linking);
    }

    [Fact]
    public async Task A_save_with_keyword_link_settings_changes_them()
    {
        var policy = SeoPolicy.Create(Starter, RuleCatalog.Find, "user-2", TestClock.Start, null);
        Stored(policy);

        var result = await Save.Handle(new SavePolicyCommand(1, Starter with { Linking = new LinkingSettings(true, 3, "NoFollow", "tag/") }, null),
            TestContext.Current.CancellationToken);

        result.Value.Linking.ShouldBe(new LinkingSettings(true, 3, "nofollow", "/tag"));
    }

    [Fact]
    public async Task A_save_with_wrong_keyword_link_settings_is_refused()
    {
        Stored(null);
        var result = await Save.Handle(new SavePolicyCommand(0, Starter with { Linking = new LinkingSettings(true, 500) }, null),
            TestContext.Current.CancellationToken);
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task A_first_save_without_keyword_link_settings_takes_the_starter_ones()
    {
        Stored(null);
        var result = await Save.Handle(new SavePolicyCommand(0, Starter with { Linking = null }, null), TestContext.Current.CancellationToken);
        result.Value.Linking.ShouldBe(LinkingSettings.Starter);
    }

    [Fact]
    public void A_version_saved_before_keyword_links_shows_the_starter_ones_as_new()
    {
        var old = new PolicySnapshot(2, false, "user-2", TestClock.Start, null, Starter with { Linking = null });
        var dto = PolicyDto.From(old, _catalog);
        dto.Linking.ShouldBe(LinkingSettings.Starter);
        dto.LinkingIsNew.ShouldBeTrue();
        PolicyDto.From(PolicyReader.Starter(_catalog), _catalog).LinkingIsNew.ShouldBeFalse();
    }

    [Fact]
    public async Task Only_stored_versions_can_be_read()
    {
        var stored = new PolicySnapshot(1, false, SeoPolicy.StarterActor, TestClock.Start, StarterPolicySeeder.Comment, Starter);
        _history.GetAsync(1, Arg.Any<CancellationToken>()).Returns(stored);
        var handler = new GetPolicyVersionHandler(_history, _catalog);
        var ct = TestContext.Current.CancellationToken;

        var first = (await handler.Handle(new GetPolicyVersionQuery(1), ct)).Value;
        first.Version.ShouldBe(1);
        first.IsStarter.ShouldBeFalse();
        first.SavedBy.ShouldBe(SeoPolicy.StarterActor);
        (await handler.Handle(new GetPolicyVersionQuery(0), ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await handler.Handle(new GetPolicyVersionQuery(7), ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await handler.Handle(new GetPolicyVersionQuery(-1), ct)).Status.ShouldBe(ResultStatus.NotFound);
        await _history.DidNotReceive().GetAsync(0, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_seed_saves_the_starter_policy_as_version_1_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeder = new StarterPolicySeeder(_policies, _catalog, _events, _clock);
        _policies.AnyAsync(Arg.Any<ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>()).Returns(false);

        (await seeder.SeedAsync(ct)).ShouldBeTrue();

        await _policies.Received(1).AddAsync(Arg.Is<SeoPolicy>(p => p.Version == 1 && p.UpdatedBy == SeoPolicy.StarterActor
            && p.Versions.Single().Comment == StarterPolicySeeder.Comment), Arg.Any<CancellationToken>());
        _events.Received(1).Publish(SeoEvents.PolicyChanged,
            Arg.Is<PolicyChanged>(e => e.Version == 1 && e.ChangedBy == SeoPolicy.StarterActor && e.Languages.Count == 0),
            SeoEvents.PolicySubject);

        _policies.ClearReceivedCalls();
        _events.ClearReceivedCalls();
        _policies.AnyAsync(Arg.Any<ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>()).Returns(true);

        (await seeder.SeedAsync(ct)).ShouldBeFalse();

        await _policies.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        _events.DidNotReceiveWithAnyArgs().Publish(default!, default!, default!);
    }

    [Fact]
    public async Task The_seeded_version_1_is_edited_like_any_other()
    {
        Stored(SeoPolicy.Create(Starter, RuleCatalog.Find, SeoPolicy.StarterActor, TestClock.Start, StarterPolicySeeder.Comment));

        var result = await Save.Handle(new SavePolicyCommand(1, WithProfiles("ar"), null), TestContext.Current.CancellationToken);

        result.Value.Version.ShouldBe(2);
        result.Value.SavedBy.ShouldBe("user-1");
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Paging_the_history_is_checked(int page, int pageSize)
    {
        var handler = new ListPolicyVersionsHandler(_history, Options.Create(new SeoOptions()));

        (await handler.Handle(new ListPolicyVersionsQuery(page, pageSize), default)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task The_rule_list_is_the_catalog()
    {
        var rules = await new ListRulesHandler(_catalog).Handle(new ListRulesQuery(), TestContext.Current.CancellationToken);

        rules.Value.Select(r => r.Key).ShouldBe(RuleCatalog.BuiltIn.Select(r => r.Key));
    }
}
