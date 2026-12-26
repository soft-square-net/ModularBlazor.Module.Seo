using Ardalis.Result;
using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Indexing;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Core.Site;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;
using Microsoft.Extensions.DependencyInjection;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;

/// <summary>
/// Phase 3 over the real DbContext: manual redirects (one per old address, no chains), the site's public answers
/// (settings, redirects, head values with thin tags from the link graph, robots.txt), and the one-time upgrade of a
/// policy saved before the site settings.
/// </summary>
public sealed class SiteDataTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly IRuleCatalog Catalog = new BuiltInRuleCatalog();

    private readonly SeoDatabase _database = new();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();

    public SiteDataTests() => _access.UserId.Returns("editor-1");

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<T> WithRedirectsAsync<T>(Func<RedirectHandlers, Task<T>> act, int maxRedirects = 20_000)
    {
        await using var context = _database.For("acme");
        var handlers = new RedirectHandlers(new EfRepository<Redirect>(context), _access,
            Options.Create(new SeoOptions { MaxRedirects = maxRedirects }), new FixedClock(Now));
        return await act(handlers);
    }

    private Task<Result<RedirectDto>> AddAsync(string from, string? to, int status = 301) =>
        WithRedirectsAsync(async h => await h.Handle(new AddRedirectCommand(new RedirectInput(from, to, status, null)), Ct));

    [Fact]
    public async Task A_redirect_is_added_written_the_stored_way_and_listed()
    {
        var added = await AddAsync("/old-section/", "/ar/news/");
        await AddAsync("/%D8%A3%D8%AE%D8%A8%D8%A7%D8%B1", "https://other.example.com/x", 302);
        await AddAsync("/gone", null, 410);

        added.IsSuccess.ShouldBeTrue();
        added.Value.ShouldSatisfyAllConditions(r => r.From.ShouldBe("/old-section"), r => r.To.ShouldBe("/ar/news"), r => r.UpdatedBy.ShouldBe("editor-1"));
        var page = await WithRedirectsAsync(async h => (await h.Handle(new ListRedirectsQuery(null, 1, 2), Ct)).Value);
        page.Total.ShouldBe(3);
        page.Items.Select(r => r.From).ShouldBe(["/gone", "/old-section"]);
        (await WithRedirectsAsync(async h => (await h.Handle(new ListRedirectsQuery("other.example"), Ct)).Value)).Items
            .ShouldHaveSingleItem().From.ShouldBe("/أخبار");
    }

    [Fact]
    public async Task An_old_address_redirects_once()
    {
        await AddAsync("/a", "/b");

        var again = await AddAsync("/a/", "/c");

        again.Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task Chains_are_refused_both_ways()
    {
        await AddAsync("/b", "/c");
        await AddAsync("/gone", null, 410);

        var toAnOldAddress = await AddAsync("/a", "/b");
        var toAGoneAddress = await AddAsync("/x", "/gone");
        var fromATarget = await AddAsync("/c", "/d");

        toAnOldAddress.Status.ShouldBe(ResultStatus.Invalid);
        toAnOldAddress.ValidationErrors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("'/b' itself redirects to '/c'");
        toAGoneAddress.ValidationErrors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("is gone");
        fromATarget.Status.ShouldBe(ResultStatus.Invalid);
        fromATarget.ValidationErrors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("'/b' redirects to '/c'");
    }

    [Fact]
    public async Task A_redirect_is_changed_moved_to_another_old_address_and_removed()
    {
        var id = (await AddAsync("/a", "/b")).Value.Id;

        var changed = await WithRedirectsAsync(async h => await h.Handle(new ChangeRedirectCommand(id, new RedirectInput("/a", null, 410, "closed")), Ct));
        changed.Value.ShouldSatisfyAllConditions(r => r.Status.ShouldBe(410), r => r.To.ShouldBeNull(), r => r.Note.ShouldBe("closed"));

        var moved = await WithRedirectsAsync(async h => await h.Handle(new ChangeRedirectCommand(id, new RedirectInput("/a2", "/b", 301, null)), Ct));
        moved.Value.From.ShouldBe("/a2");
        (await WithRedirectsAsync(async h => (await h.Handle(new ListRedirectsQuery(null), Ct)).Value)).Items.Select(r => r.From).ShouldBe(["/a2"]);

        var removed = await WithRedirectsAsync(async h => await h.Handle(new RemoveRedirectCommand(moved.Value.Id), Ct));
        removed.Status.ShouldBe(ResultStatus.NoContent);
        (await WithRedirectsAsync(async h => (await h.Handle(new RemoveRedirectCommand(moved.Value.Id), Ct)).Status)).ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task Bad_redirects_and_too_many_are_refused()
    {
        (await AddAsync("/", "/en")).Status.ShouldBe(ResultStatus.Invalid);
        (await AddAsync("/a", "/b", 307)).Status.ShouldBe(ResultStatus.Invalid);
        await AddAsync("/one", "/x");

        var full = await WithRedirectsAsync(async h => await h.Handle(new AddRedirectCommand(new RedirectInput("/two", "/x", 301, null)), Ct), maxRedirects: 1);

        full.Status.ShouldBe(ResultStatus.Invalid);
        full.ValidationErrors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("at most 1 redirects");
    }

    private async Task StorePolicyAsync(PolicyDocument policy, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        context.Add(SeoPolicy.Create(policy, RuleCatalog.Find, "editor-1", Now, null));
        await context.SaveChangesAsync(Ct);
    }

    private Task IndexAsync(int postId, string culture, params string[] concepts) => IndexInSectionAsync(postId, culture, null, concepts);

    private async Task IndexInSectionAsync(int postId, string culture, string? section, params string[] concepts)
    {
        await using var context = _database.For("acme");
        var post = new IndexedPost(postId, $"p{postId}");
        post.Update(1, "post.news", $"Post {postId}", section, Now, Now, false, Now);
        context.Add(post);
        context.Add(new IndexedPage(postId, culture, $"/news/post-{postId}", $"Post {postId}"));
        foreach (var concept in concepts) context.Add(new IndexedConcept(postId, concept, "keywords"));
        await context.SaveChangesAsync(Ct);
    }

    private async Task<T> AnswerAsync<T>(Func<SiteAnswerHandlers, ValueTask<Result<T>>> ask, bool indexable = true)
    {
        await using var context = _database.For("acme");
        var tenant = Substitute.For<ITenantContext>();
        tenant.Tenant.Returns(new TenantInfo("acme", "Acme", TenantStatus.Active, ["acme.local", "www.acme.com"], "", ""));
        var handlers = new SiteAnswerHandlers(new PolicyReader(new EfRepository<SeoPolicy>(context), Catalog), Indexing(indexable), tenant,
            new EfRepository<Redirect>(context), new LinkGraphStore(context), Options.Create(new SeoOptions()));
        var result = await ask(handlers);
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.ValidationErrors.Select(e => e.ErrorMessage)));
        return result.Value;
    }

    private static SiteIndexing Indexing(bool indexable)
    {
        var flag = Substitute.For<IEnvironmentIndexing>();
        flag.Indexable.Returns(indexable);
        return new SiteIndexing(new ServiceCollection().AddSingleton(flag).BuildServiceProvider());
    }

    [Fact]
    public async Task The_settings_answer_gives_Site_the_hosts_AMP_and_the_tag_pages()
    {
        await StorePolicyAsync(StarterPolicy.Create() with
        {
            Profiles = new Dictionary<string, PublicationProfile> { ["ar"] = new(Name: "اليومية", PrimaryHost: "ar.acme.com"), ["en"] = new(Name: "Daily") },
            Publication = new PublicationSettings(true, "www.acme.com")
        });

        var settings = await AnswerAsync(h => h.Handle(new GetSiteSettingsQuery(), Ct));

        settings.ShouldSatisfyAllConditions(
            s => s.Version.ShouldBe(1),
            s => s.Indexable.ShouldBeTrue(),
            s => s.Amp.ShouldBeTrue(),
            s => s.PrimaryHost.ShouldBe("www.acme.com"),
            s => s.Hosts.ShouldBe(new Dictionary<string, string> { ["ar"] = "ar.acme.com", ["en"] = "www.acme.com" }),
            s => s.Languages.ShouldBe(["ar", "en"]),
            s => s.TagPrefix.ShouldBe("/tags"),
            s => s.ThinTagThreshold.ShouldBe(3),
            s => s.LlmsTxt.ShouldBeFalse());
    }

    [Fact]
    public async Task Without_a_policy_or_a_primary_host_the_tenants_first_host_is_the_primary_one_and_there_is_no_AMP()
    {
        var settings = await AnswerAsync(h => h.Handle(new GetSiteSettingsQuery(), Ct), indexable: false);

        settings.ShouldSatisfyAllConditions(s => s.Version.ShouldBe(0), s => s.Indexable.ShouldBeFalse(), s => s.Amp.ShouldBeFalse(),
            s => s.PrimaryHost.ShouldBe("acme.local"), s => s.Hosts.ShouldBeEmpty());
    }

    [Fact]
    public async Task The_redirects_answer_lists_every_redirect()
    {
        await AddAsync("/b-old", "/b");
        await AddAsync("/a-old", null, 410);

        var answer = await AnswerAsync(h => h.Handle(new GetSiteRedirectsQuery(), Ct));

        answer.Items.ShouldBe([new SiteRedirect("/a-old", null, 410), new SiteRedirect("/b-old", "/b", 301)]);
    }

    [Fact]
    public async Task The_sitemaps_find_the_sections_and_named_concepts_most_posts_first()
    {
        await IndexInSectionAsync(1, "en", "press1-12", "metro", "cairo");
        await IndexInSectionAsync(2, "en", "press2-12", "metro");
        await IndexInSectionAsync(3, "ar", "press1-7", "metro", "cairo", "tram");
        await IndexInSectionAsync(4, "ar", "press1-7");
        await IndexInSectionAsync(5, "ar", "press1-7");
        await IndexInSectionAsync(6, "en", null, "tram");

        await using var context = _database.For("acme");
        var graph = new LinkGraphStore(context);
        (await graph.SectionsAsync(10, Ct)).ShouldBe(["press1-7", "press1-12", "press2-12"]);
        (await graph.SectionsAsync(1, Ct)).ShouldBe(["press1-7"]);
        (await graph.NamedConceptsAsync(10, Ct)).ShouldBe(["metro", "cairo", "tram"]);
        (await graph.NamedConceptsAsync(2, Ct)).ShouldBe(["metro", "cairo"]);
        await using var other = _database.For("other");
        (await new LinkGraphStore(other).NamedConceptsAsync(10, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_tag_is_thin_while_fewer_posts_name_it_in_the_language_than_the_threshold()
    {
        await StorePolicyAsync(StarterPolicy.Create() with
        {
            Profiles = new Dictionary<string, PublicationProfile> { ["en"] = new(Name: "Daily"), ["ar"] = new(Name: "اليومية") }
        });
        await IndexAsync(1, "en", "metro");
        await IndexAsync(2, "en-gb", "metro");
        await IndexAsync(3, "ar", "metro");
        await IndexAsync(4, "en", "cairo");

        await using (var context = _database.For("acme"))
        {
            var graph = new LinkGraphStore(context);
            (await graph.PostsNamingCountAsync("metro", "en", Ct)).ShouldBe(2);
            (await graph.PostsNamingCountAsync("metro", "ar", Ct)).ShouldBe(1);
        }

        var en = await AnswerAsync(h => h.Handle(new GetSiteHeadQuery("tag", "en", "Metro", null, "metro", 2), Ct));
        en.ShouldBe(new SiteHeadDto("tag", "en", 2, "Metro – page 2 – Daily", null, true, SiteHead.Thin));

        await AddPostsAsync();
        var later = await AnswerAsync(h => h.Handle(new GetSiteHeadQuery("tag", "en", "Metro", "Trains", "metro"), Ct));
        later.ShouldSatisfyAllConditions(h => h.Noindex.ShouldBeFalse(), h => h.Description.ShouldBe("Trains"));

        var home = await AnswerAsync(h => h.Handle(new GetSiteHeadQuery("home", "AR", null, null, null), Ct));
        home.Title.ShouldBe("اليومية");
    }

    private Task AddPostsAsync() => IndexAsync(5, "en", "metro");

    [Fact]
    public async Task A_head_question_names_its_page_and_language()
    {
        await using var context = _database.For("acme");
        var tenant = Substitute.For<ITenantContext>();
        var handlers = new SiteAnswerHandlers(new PolicyReader(new EfRepository<SeoPolicy>(context), Catalog), Indexing(true), tenant,
            new EfRepository<Redirect>(context), new LinkGraphStore(context), Options.Create(new SeoOptions()));

        (await handlers.Handle(new GetSiteHeadQuery("author", "en", "x", null, null), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await handlers.Handle(new GetSiteHeadQuery("tag", null, "x", null, null), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await handlers.Handle(new GetSiteHeadQuery("section", "en", null, null, null), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await handlers.Handle(new GetSiteHeadQuery("home", "en", null, null, null, 0), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task Robots_and_tdmrep_are_served_and_any_other_path_is_404()
    {
        await StorePolicyAsync(StarterPolicy.Create() with { Publication = new PublicationSettings(false, "www.acme.com") });
        await using var context = _database.For("acme");
        var services = new ServiceCollection();
        services.AddScoped<ISiteFile>(sp => new RobotsFile(sp));
        services.AddScoped<ISiteFile, TdmRepFile>();
        services.AddScoped<ISiteFile, FakeSitemap>();
        await using var provider = services.BuildServiceProvider();
        var tenant = Substitute.For<ITenantContext>();
        var handler = new GetSiteFileHandler(provider.GetServices<ISiteFile>(), new PolicyReader(new EfRepository<SeoPolicy>(context), Catalog),
            Indexing(true), tenant, Options.Create(new SeoOptions()));

        var robots = (await handler.Handle(new GetSiteFileQuery("/robots.txt"), Ct)).Value;
        robots.ContentType.ShouldBe("text/plain; charset=utf-8");
        robots.MaxAgeSeconds.ShouldBe(3600);
        robots.Body.ShouldContain("User-agent: GPTBot");
        robots.Body.ShouldContain("Sitemap: https://www.acme.com/sitemap.xml\n");

        var tdm = (await handler.Handle(new GetSiteFileQuery(".well-known/tdmrep.json"), Ct)).Value;
        tdm.Body.ShouldBe("""[{"location":"/","tdm-reservation":1}]""");

        (await handler.Handle(new GetSiteFileQuery("llms.txt"), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await handler.Handle(new GetSiteFileQuery("sitemap.xml"), Ct)).Status.ShouldBe(ResultStatus.NotFound); // the fake has nothing yet
    }

    /// <summary>A sitemap as wave 10b will add one: listed in robots.txt.</summary>
    private sealed class FakeSitemap : ISiteFile
    {
        public bool Serves(string path) => path == "sitemap.xml";
        public string? SitemapPath => "sitemap.xml";
        public Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct) => Task.FromResult<SiteFile?>(null);
    }

    private async Task<int?> UpgradeAsync()
    {
        await using var context = _database.For("acme");
        var events = new IntegrationEvents<SeoDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<SeoDbContext>(new IntegrationEventsOptions { Source = "seo" }));
        return await new SitePolicyUpgrader(new EfRepository<SeoPolicy>(context), new PolicyHistory(context), Catalog, events, TimeProvider.System)
            .UpgradeAsync(Ct);
    }

    [Fact]
    public async Task A_policy_saved_before_phase_3_gets_the_site_settings_and_tag_pages_once()
    {
        var before = StarterPolicy.Create() with
        {
            Site = null,
            Publication = null,
            Linking = new LinkingSettings(true, 4, "nofollow", null),
            Profiles = new Dictionary<string, PublicationProfile> { ["ar"] = new(Name: "اليومية") }
        };
        await StorePolicyAsync(before);

        (await UpgradeAsync()).ShouldBe(2);
        (await UpgradeAsync()).ShouldBeNull();

        await using var check = _database.For("acme");
        var policy = (await check.Policies.SingleAsync(Ct)).Read();
        policy.Site.ShouldBe(SiteSettings.Starter);
        policy.Publication.ShouldBe(PublicationSettings.Starter);
        policy.Linking.ShouldBe(new LinkingSettings(true, 4, "nofollow", "/tags"));
        policy.Profiles["ar"].Name.ShouldBe("اليومية");
        (await check.PolicyVersions.SingleAsync(v => v.Number == 2, Ct)).Comment.ShouldBe(SitePolicyUpgrader.Comment);
        (await check.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task The_upgrade_keeps_a_tag_prefix_the_tenant_chose_and_leaves_a_policy_with_site_settings_alone()
    {
        await StorePolicyAsync(StarterPolicy.Create() with { Site = null, Linking = new LinkingSettings(true, 10, null, "/topics") });
        (await UpgradeAsync()).ShouldBe(2);
        await using (var check = _database.For("acme"))
            (await check.Policies.SingleAsync(Ct)).Read().Linking!.TagPrefix.ShouldBe("/topics");

        await StorePolicyAsync(StarterPolicy.Create(), "other");
        await using var other = _database.For("other");
        var events = new IntegrationEvents<SeoDbContext>(other, new IntegrationEventContext(),
            new IntegrationEventsSettings<SeoDbContext>(new IntegrationEventsOptions { Source = "seo" }));
        (await new SitePolicyUpgrader(new EfRepository<SeoPolicy>(other), new PolicyHistory(other), Catalog, events, TimeProvider.System)
            .UpgradeAsync(Ct)).ShouldBeNull();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
