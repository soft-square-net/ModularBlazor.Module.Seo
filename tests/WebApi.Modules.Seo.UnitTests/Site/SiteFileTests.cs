using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Indexing;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.Core.Site;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using Ardalis.Specification;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Site;

/// <summary>
/// The sitemaps, the news sitemap, the feeds and llms.txt as <see cref="ISiteFile"/>s, over a fake of Content's public
/// lists (<see cref="FakeLists"/>) and of the link graph: what is listed and left out, hosts and alternates, parts by month,
/// thin tags, caching, the indexable flag and robots.txt's Sitemap lines.
/// </summary>
public sealed class SiteFileTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly XNamespace Sm = SitemapXml.SitemapNs;
    private static readonly XNamespace Xhtml = SitemapXml.XhtmlNs;
    private static readonly XNamespace News = SitemapXml.NewsNs;
    private static readonly XNamespace Image = SitemapXml.ImageNs;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeLists _lists = new();
    private readonly ILinkGraphStore _graph = Substitute.For<ILinkGraphStore>();
    private readonly SeoOptions _options = new();
    private FakeTournaments? _tournaments;
    private FakeListings? _listings;

    public SiteFileTests()
    {
        _graph.SectionsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(["press1-12", "legacy", "press2-12"]);
        _graph.NamedConceptsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(["501", "502"]);
        _graph.PostsNamingCountAsync("501", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(5);
        _graph.PostsNamingCountAsync("502", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(2); // thin under 3
        _graph.CornerstonesAsync(Arg.Any<CancellationToken>()).Returns([new Cornerstone(7, Cornerstone.FromEditor, "editor", Now)]);
        _graph.PostsAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns([new IndexedPost(7, "p-old")]);

        _lists.Terms["12"] = new SiteListSubject("12", "Sports", "sports", "Games and scores", "en");
        _lists.Concepts["501"] = new SiteListSubject("501", "Metro", "metro", "The city's metro", "en");
        _lists.Concepts["502"] = new SiteListSubject("502", "Tram", "tram", null, "en");

        // Two languages; one post in both, and posts that must be left out.
        Post("p-new", "en", "/en/news/metro-opens", Now.AddHours(-2), ["ar"], terms: ["12"], concepts: ["501"]);
        Post("p-new", "ar", "/ar/news/افتتاح-المترو", Now.AddHours(-2), ["ar"], terms: ["12"], concepts: ["501"]);
        Post("p-noindex", "en", "/en/news/hidden", Now.AddHours(-3), noIndex: true);
        Post("p-copy", "en", "/en/news/copy", Now.AddHours(-4), elsewhere: true);
        Post("p-opinion", "en", "/en/opinion/view", Now.AddHours(-5));
        Post("p-search", "en", "/search/x", Now.AddHours(-6));
        Post("p-old", "en", "/en/news/older", new DateTimeOffset(2026, 11, 3, 8, 0, 0, TimeSpan.Zero), terms: ["12"]);
    }

    private void Post(string id, string language, string path, DateTimeOffset first, string[]? also = null, bool noIndex = false,
        bool elsewhere = false, string[]? terms = null, string[]? concepts = null)
    {
        var item = new SiteListItem(id, "post.news", $"Title {id} {language}", $"Summary {id}",
            new SiteListImage("f-" + id, $"https://cdn.daily.com/{id}.webp", 1600, 900, "Alt " + id), first, first, first.AddMinutes(30),
            path, [], noIndex, elsewhere ? "https://elsewhere.example/x" : null, elsewhere);
        _lists.Items.Add((language, item, terms ?? [], concepts ?? []));
        // Every language version of the post names every address, its own language first (as Content gives them).
        var versions = _lists.Items.Where(i => i.Item.PublicId == id).ToList();
        var addresses = versions.Select(v => new SiteAddress(v.Language, v.Item.Path)).OrderBy(a => a.Culture == "en" ? 0 : 1).ToList();
        for (var n = 0; n < _lists.Items.Count; n++)
            if (_lists.Items[n].Item.PublicId == id) _lists.Items[n] = _lists.Items[n] with { Item = _lists.Items[n].Item with { Addresses = addresses } };
    }

    private static PolicyDocument Policy(bool llms = true, string? tagPrefix = "/tags") => StarterPolicy.Create() with
    {
        Profiles = new Dictionary<string, PublicationProfile>
        {
            ["en"] = new(Name: "Daily", GoogleNewsName: "The Daily", Description: "News of the day", AlternateName: "TD"),
            ["ar"] = new(Name: "اليومية", PrimaryHost: "ar.daily.com")
        },
        Publication = new PublicationSettings(false, "www.daily.com"),
        Site = new SiteSettings(Disallow: ["/search"], SitemapLeaveOut: ["/opinion"], LlmsTxt: llms),
        Linking = LinkingSettings.Starter with { TagPrefix = tagPrefix }
    };

    private IServiceProvider Services(bool indexable = true)
    {
        var s = new ServiceCollection();
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns("acme");
        tenant.Tenant.Returns(new TenantInfo("acme", "Acme", TenantStatus.Active, ["acme.local"], "", ""));
        var indexing = Substitute.For<IEnvironmentIndexing>();
        indexing.Indexable.Returns(indexable);
        s.AddSingleton(tenant);
        s.AddSingleton(indexing);
        s.AddSingleton<SiteIndexing>();
        s.AddSingleton<ISiteLists>(_lists);
        if (_tournaments is not null) s.AddSingleton<ISiteTournaments>(_tournaments);
        if (_listings is not null) s.AddSingleton<ISiteListings>(_listings);
        s.AddSingleton(_graph);
        s.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions()));
        s.AddSingleton(Options.Create(_options));
        s.AddSingleton<TimeProvider>(new TestClock(Now));
        s.AddScoped<SiteCatalog>();
        s.AddScoped<SitemapPlan>();
        s.AddScoped<ISiteFile, RobotsFile>();
        s.AddScoped<ISiteFile, TdmRepFile>();
        s.AddScoped<ISiteFile, SitemapIndexFile>();
        s.AddScoped<ISiteFile, NewsSitemapFile>();
        s.AddScoped<ISiteFile, SitemapPartFile>();
        s.AddScoped<ISiteFile, FeedFile>();
        s.AddScoped<ISiteFile, LlmsTxtFile>();
        return s.BuildServiceProvider();
    }

    private async Task<Result<SiteFile>> GetAsync(string path, PolicyDocument? policy = null, bool indexable = true, IServiceProvider? services = null)
    {
        services ??= Services(indexable);
        var reader = Substitute.For<IReadRepository<SeoPolicy>>();
        reader.FirstOrDefaultAsync(Arg.Any<ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>())
            .Returns(SeoPolicy.Create(policy ?? Policy(), RuleCatalog.Find, "editor", Now, null));
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var handler = new GetSiteFileHandler(sp.GetServices<ISiteFile>(), new PolicyReader(reader, new BuiltInRuleCatalog()),
            sp.GetRequiredService<SiteIndexing>(), sp.GetRequiredService<ITenantContext>(), Options.Create(_options));
        return await handler.Handle(new GetSiteFileQuery(path), Ct);
    }

    private async Task<XDocument> XmlAsync(string path, PolicyDocument? policy = null)
    {
        var file = await GetAsync(path, policy);
        file.IsSuccess.ShouldBeTrue(string.Join("; ", file.Errors));
        return XDocument.Parse(file.Value.Body);
    }

    private static IReadOnlyList<string> Locs(XDocument xml) => [.. xml.Root!.Elements().Select(e => e.Element(Sm + "loc")!.Value)];

    [Fact]
    public async Task The_index_lists_the_pages_part_and_a_part_per_month_on_the_primary_host()
    {
        var file = (await GetAsync("/sitemap.xml")).Value;

        file.ContentType.ShouldBe("application/xml; charset=utf-8");
        file.MaxAgeSeconds.ShouldBe(300);
        var index = XDocument.Parse(file.Body);
        Locs(index).ShouldBe([
            "https://www.daily.com/sitemap-pages.xml",
            "https://www.daily.com/sitemap-posts-2026-12.xml",
            "https://www.daily.com/sitemap-posts-2026-11.xml"
        ]);
        index.Root!.Elements().Last().Element(Sm + "lastmod")!.Value.ShouldBe("2026-11-03T08:30:00Z");
    }

    [Fact]
    public async Task Without_the_tournament_module_there_is_no_tournaments_part()
    {
        (await GetAsync("sitemap-tournaments.xml")).IsSuccess.ShouldBeFalse();
        Locs(XDocument.Parse((await GetAsync("/sitemap.xml")).Value.Body)).ShouldNotContain(l => l.Contains("tournaments", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Published_tournaments_get_a_part_with_the_list_page_and_each_tournament_in_every_language_with_alternates()
    {
        _tournaments = new FakeTournaments(7, 3);

        var part = await XmlAsync("sitemap-tournaments.xml");

        Locs(part).ShouldBe([
            "https://www.daily.com/en/tournaments", "https://ar.daily.com/ar/tournaments",
            "https://www.daily.com/en/tournaments/7", "https://ar.daily.com/ar/tournaments/7",
            "https://www.daily.com/en/tournaments/3", "https://ar.daily.com/ar/tournaments/3"
        ], ignoreOrder: true);
        var seven = part.Root!.Elements(Sm + "url").First(u => u.Element(Sm + "loc")!.Value == "https://ar.daily.com/ar/tournaments/7");
        seven.Elements(Xhtml + "link").Select(l => (l.Attribute("hreflang")!.Value, l.Attribute("href")!.Value)).ShouldBe([
            ("en", "https://www.daily.com/en/tournaments/7"), ("ar", "https://ar.daily.com/ar/tournaments/7"), ("x-default", "https://ar.daily.com/ar/tournaments/7")], ignoreOrder: true); // the first language, as the section and tag pages do
        seven.Element(Sm + "lastmod").ShouldBeNull();
        Locs(XDocument.Parse((await GetAsync("/sitemap.xml")).Value.Body)).ShouldContain("https://www.daily.com/sitemap-tournaments.xml");
    }

    [Fact]
    public async Task Each_match_page_is_listed_after_the_tournaments_in_every_language_and_nothing_more_when_turned_off()
    {
        _tournaments = new FakeTournaments(7, 3);
        _tournaments.Matches[7] = [1, 2];
        _tournaments.Matches[99] = [5]; // not a published tournament of the list: ignored

        var part = await XmlAsync("sitemap-tournaments.xml");

        Locs(part).ShouldContain("https://www.daily.com/en/tournaments/7/matches/1");
        Locs(part).ShouldContain("https://ar.daily.com/ar/tournaments/7/matches/2");
        Locs(part).ShouldNotContain(l => l.Contains("/3/matches/", StringComparison.Ordinal) || l.Contains("/99/", StringComparison.Ordinal));
        var match = part.Root!.Elements(Sm + "url").First(u => u.Element(Sm + "loc")!.Value == "https://ar.daily.com/ar/tournaments/7/matches/1");
        match.Elements(Xhtml + "link").Select(l => l.Attribute("hreflang")!.Value).ShouldBe(["en", "ar", "x-default"], ignoreOrder: true);
        match.Element(Sm + "lastmod").ShouldBeNull();

        _options.Tournaments.IncludeMatches = false;
        _tournaments.MatchPagesAsked.Clear();
        Locs(await XmlAsync("sitemap-tournaments.xml")).ShouldNotContain(l => l.Contains("/matches/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Each_team_page_is_listed_after_the_matches_in_every_language_and_nothing_more_when_turned_off_or_not_given()
    {
        _tournaments = new FakeTournaments(7, 3);
        _tournaments.Teams[7] = [11, 12];
        _tournaments.Teams[99] = [5]; // not a published tournament of the list: ignored

        var part = await XmlAsync("sitemap-tournaments.xml");

        Locs(part).ShouldContain("https://www.daily.com/en/tournaments/7/teams/11");
        Locs(part).ShouldContain("https://ar.daily.com/ar/tournaments/7/teams/12");
        Locs(part).ShouldNotContain(l => l.Contains("/teams/5", StringComparison.Ordinal));
        var team = part.Root!.Elements(Sm + "url").First(u => u.Element(Sm + "loc")!.Value == "https://ar.daily.com/ar/tournaments/7/teams/11");
        team.Elements(Xhtml + "link").Select(l => (l.Attribute("hreflang")!.Value, l.Attribute("href")!.Value)).ShouldBe(
            [("en", "https://www.daily.com/en/tournaments/7/teams/11"), ("ar", "https://ar.daily.com/ar/tournaments/7/teams/11"), ("x-default", "https://ar.daily.com/ar/tournaments/7/teams/11")], ignoreOrder: true);

        _options.Tournaments.IncludeTeams = false;
        Locs(await XmlAsync("sitemap-tournaments.xml")).ShouldNotContain(l => l.Contains("/teams/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_team_limit_stops_the_teams_and_a_tournament_without_team_ids_adds_none()
    {
        _tournaments = new FakeTournaments(7);
        Locs(await XmlAsync("sitemap-tournaments.xml")).ShouldNotContain(l => l.Contains("/teams/", StringComparison.Ordinal));

        _tournaments.Teams[7] = [1, 2, 3, 4];
        _options.Tournaments.MaxTeams = 2;
        Locs(await XmlAsync("sitemap-tournaments.xml")).Count(l => l.StartsWith("https://www.daily.com/en/tournaments/7/teams/", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task A_tournament_module_without_a_match_list_adds_none_and_the_limit_stops_the_matches()
    {
        _tournaments = new FakeTournaments(7);
        Locs(await XmlAsync("sitemap-tournaments.xml")).ShouldNotContain(l => l.Contains("/matches/", StringComparison.Ordinal));

        _tournaments.Matches[7] = [1, 2, 3, 4];
        _options.Tournaments.MaxMatches = 2;
        Locs(await XmlAsync("sitemap-tournaments.xml")).Count(l => l.StartsWith("https://www.daily.com/en/tournaments/7/matches/", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task The_prefix_follows_the_setting_and_a_path_left_out_of_sitemaps_is_left_out()
    {
        _tournaments = new FakeTournaments(7);
        _options.Tournaments.PathPrefix = "/opinion/";

        // /opinion is left out of the sitemaps by the policy: nothing of it is listed, and with nothing there is no part.
        (await GetAsync("sitemap-tournaments.xml")).IsSuccess.ShouldBeFalse();
        _options.Tournaments.PathPrefix = "competitions";
        Locs(await XmlAsync("sitemap-tournaments.xml")).ShouldContain("https://www.daily.com/en/competitions/7");
    }

    [Fact]
    public async Task Turned_off_nothing_is_asked_and_a_large_list_is_read_page_by_page_up_to_the_limit()
    {
        _tournaments = new FakeTournaments(Enumerable.Range(1, 250).ToArray());
        _options.Tournaments.Enabled = false;
        (await GetAsync("sitemap-tournaments.xml")).IsSuccess.ShouldBeFalse();
        _tournaments.Asked.ShouldBeEmpty();

        _options.Tournaments.Enabled = true;
        _options.Tournaments.MaxTournaments = 150;
        var part = await XmlAsync("sitemap-tournaments.xml");

        _tournaments.Asked.ShouldBe([1, 2]);
        Locs(part).Count(l => l.StartsWith("https://www.daily.com/en/tournaments/", StringComparison.Ordinal)).ShouldBe(150);
    }

    [Fact]
    public async Task Tournament_down_is_a_failure_not_an_empty_part()
    {
        _tournaments = new FakeTournaments(7) { Down = true };

        var file = await GetAsync("sitemap-tournaments.xml");

        file.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_the_real_estate_module_there_is_no_properties_part()
    {
        (await GetAsync("sitemap-properties.xml")).IsSuccess.ShouldBeFalse();
        Locs(XDocument.Parse((await GetAsync("/sitemap.xml")).Value.Body)).ShouldNotContain(l => l.Contains("properties", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Listings_on_the_market_get_a_part_with_the_search_page_and_each_listing_in_every_language_with_alternates_and_lastmod()
    {
        var changed = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        _listings = new FakeListings([new SiteListingEntry(12, changed), new SiteListingEntry(40, null)]);

        var part = await XmlAsync("sitemap-properties.xml");

        Locs(part).ShouldBe([
            "https://www.daily.com/en/properties", "https://ar.daily.com/ar/properties",
            "https://www.daily.com/en/properties/12", "https://ar.daily.com/ar/properties/12",
            "https://www.daily.com/en/properties/40", "https://ar.daily.com/ar/properties/40"
        ], ignoreOrder: true);
        var twelve = part.Root!.Elements(Sm + "url").First(u => u.Element(Sm + "loc")!.Value == "https://ar.daily.com/ar/properties/12");
        twelve.Element(Sm + "lastmod")!.Value.ShouldBe("2026-12-20T10:00:00Z");
        twelve.Elements(Xhtml + "link").Select(l => (l.Attribute("hreflang")!.Value, l.Attribute("href")!.Value)).ShouldBe([
            ("en", "https://www.daily.com/en/properties/12"), ("ar", "https://ar.daily.com/ar/properties/12"), ("x-default", "https://ar.daily.com/ar/properties/12")], ignoreOrder: true);
        Locs(XDocument.Parse((await GetAsync("/sitemap.xml")).Value.Body)).ShouldContain("https://www.daily.com/sitemap-properties.xml");
    }

    [Fact]
    public async Task Real_estate_turned_off_is_not_asked_a_large_feed_is_read_page_by_page_to_the_limit_and_down_is_a_failure()
    {
        _listings = new FakeListings([.. Enumerable.Range(1, 250).Select(i => new SiteListingEntry(i, null))]);
        _options.RealEstate.Enabled = false;
        (await GetAsync("sitemap-properties.xml")).IsSuccess.ShouldBeFalse();
        _listings.Asked.ShouldBeEmpty();

        _options.RealEstate.Enabled = true;
        _options.RealEstate.MaxListings = 150;
        var part = await XmlAsync("sitemap-properties.xml");
        _listings.Asked.ShouldBe([1, 2]);
        Locs(part).Count(l => l.StartsWith("https://www.daily.com/en/properties/", StringComparison.Ordinal)).ShouldBe(150);

        _listings = new FakeListings([new SiteListingEntry(1, null)]) { Down = true };
        (await GetAsync("sitemap-properties.xml")).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task A_month_lists_each_language_on_its_host_with_alternates_and_the_lead_image_and_leaves_out_what_it_must()
    {
        var part = await XmlAsync("sitemap-posts-2026-12.xml");

        var en = "https://www.daily.com/en/news/metro-opens";
        var ar = "https://ar.daily.com/ar/news/%D8%A7%D9%81%D8%AA%D8%AA%D8%A7%D8%AD-%D8%A7%D9%84%D9%85%D8%AA%D8%B1%D9%88";
        Locs(part).ShouldBe([ar, en], ignoreOrder: true); // not noindex, canonical elsewhere, /opinion or /search
        foreach (var url in part.Root!.Elements(Sm + "url"))
        {
            url.Elements(Xhtml + "link").Select(l => (l.Attribute("hreflang")!.Value, l.Attribute("href")!.Value))
                .ShouldBe([("en", en), ("ar", ar), ("x-default", en)]);
            url.Element(Sm + "lastmod")!.Value.ShouldBe("2026-12-04T10:30:00Z");
            url.Element(Image + "image")!.Element(Image + "loc")!.Value.ShouldBe("https://cdn.daily.com/p-new.webp");
        }
    }

    [Fact]
    public async Task A_post_whose_other_language_is_not_listed_has_no_alternate_to_it()
    {
        _lists.Items.RemoveAll(i => i.Language == "ar");

        var part = await XmlAsync("sitemap-posts-2026-12.xml");

        part.Root!.Elements(Sm + "url").ShouldHaveSingleItem().Elements(Xhtml + "link").Select(l => l.Attribute("hreflang")!.Value)
            .ShouldBe(["en", "x-default"]);
    }

    [Fact]
    public async Task The_pages_part_has_home_section_and_tag_pages_and_no_thin_tags()
    {
        var part = await XmlAsync("sitemap-pages.xml");

        Locs(part).ShouldBe([
            "https://ar.daily.com/ar/", "https://www.daily.com/en/",
            "https://ar.daily.com/ar/sports", "https://www.daily.com/en/sports",
            "https://ar.daily.com/ar/tags/metro", "https://www.daily.com/en/tags/metro"
        ]);
        var home = part.Root!.Elements(Sm + "url").First();
        home.Elements(Xhtml + "link").Select(l => (l.Attribute("hreflang")!.Value, l.Attribute("href")!.Value))
            .ShouldBe([("ar", "https://ar.daily.com/ar/"), ("en", "https://www.daily.com/en/"), ("x-default", "https://www.daily.com/")]);
        _lists.Asked.ShouldContain(q => q.Kind == SiteListKind.Term && q.Subject == "legacy"); // a category without a term is tried as a slug
        _lists.Asked.Count(q => q.Kind == SiteListKind.Term && q.Subject == "12" && q.Language == "en").ShouldBe(1); // two presses, one term
    }

    [Fact]
    public async Task The_pages_part_has_the_page_of_each_kind_that_has_posts_in_the_language()
    {
        _lists.Kinds.AddRange([new("post.news", "news"), new("post.recipe", "recipes"), new("post.event", "events")]);
        var first = Now.AddDays(-1);
        _lists.Items.Add(("en", new SiteListItem("p-recipe", "post.recipe", "Soup", null, null, first, first, first,
            "/en/recipes/soup", [], false, null, false), [], []));

        var part = await XmlAsync("sitemap-pages.xml");

        // News in both languages, recipes in English only, no event: its page would be a 404.
        Locs(part).Where(l => l.EndsWith("/news", StringComparison.Ordinal) || l.EndsWith("/recipes", StringComparison.Ordinal)
                              || l.EndsWith("/events", StringComparison.Ordinal))
            .ShouldBe(["https://ar.daily.com/ar/news", "https://www.daily.com/en/news", "https://www.daily.com/en/recipes"], ignoreOrder: true);
        var recipes = part.Root!.Elements(Sm + "url").Single(u => u.Element(Sm + "loc")!.Value == "https://www.daily.com/en/recipes");
        recipes.Element(Sm + "lastmod")!.Value.ShouldBe("2026-12-03T12:00:00Z");
        recipes.Elements(Xhtml + "link").Select(l => l.Attribute("hreflang")!.Value).ShouldBe(["en", "x-default"]);
    }

    [Fact]
    public async Task A_kind_at_a_section_s_address_is_listed_once()
    {
        _lists.Kinds.Add(new("post.news", "sports"));

        var part = await XmlAsync("sitemap-pages.xml");

        Locs(part).Count(l => l == "https://www.daily.com/en/sports").ShouldBe(1);
    }

    [Fact]
    public async Task Without_tag_pages_no_tag_is_listed()
    {
        var part = await XmlAsync("sitemap-pages.xml", Policy(tagPrefix: null));

        Locs(part).ShouldNotContain(l => l.Contains("/tags/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_month_above_50000_addresses_is_split()
    {
        var first = new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);
        for (var n = 0; n < SitemapXml.MaxUrls + 1; n++)
            _lists.Items.Add(("en", new SiteListItem($"m{n}", "post.news", "t", null, null, first.AddSeconds(-n % 1000), first, first, $"/en/m/{n}",
                null, false, null, false), [], []));

        var services = Services();

        var index = XDocument.Parse((await GetAsync("sitemap.xml", services: services)).Value.Body);

        Locs(index).ShouldContain("https://www.daily.com/sitemap-posts-2026-10.xml");
        Locs(index).ShouldContain("https://www.daily.com/sitemap-posts-2026-10-2.xml");
        XDocument.Parse((await GetAsync("sitemap-posts-2026-10.xml", services: services)).Value.Body).Root!.Elements().Count().ShouldBe(SitemapXml.MaxUrls);
        XDocument.Parse((await GetAsync("sitemap-posts-2026-10-2.xml", services: services)).Value.Body).Root!.Elements().Count().ShouldBe(1);
        (await GetAsync("sitemap-posts-2026-10-3.xml", services: services)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task The_news_sitemap_leaves_out_the_kinds_the_site_names()
    {
        var policy = Policy();
        var without = policy with { Site = policy.Site! with { NewsSitemapLeaveOutKinds = ["Post.News"] } };

        Locs(await XmlAsync("sitemap-news.xml")).ShouldNotBeEmpty();
        Locs(await XmlAsync("sitemap-news.xml", without)).ShouldBeEmpty();
        Locs(await XmlAsync("sitemap-news.xml", policy with { Site = policy.Site! with { NewsSitemapLeaveOutKinds = ["post.recipe"] } }))
            .ShouldNotBeEmpty();
        Locs(await XmlAsync("sitemap-posts-2026-12.xml", without)).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_news_sitemap_has_the_last_48_hours_with_the_publication_name_and_language()
    {
        Post("p-2days", "en", "/en/news/too-old", Now.AddHours(-49));

        var file = (await GetAsync("sitemap-news.xml")).Value;

        file.MaxAgeSeconds.ShouldBe(60);
        var xml = XDocument.Parse(file.Body);
        var news = xml.Root!.Elements(Sm + "url").ToList();
        news.Select(u => u.Element(Sm + "loc")!.Value).ShouldBe([
            "https://ar.daily.com/ar/news/%D8%A7%D9%81%D8%AA%D8%AA%D8%A7%D8%AD-%D8%A7%D9%84%D9%85%D8%AA%D8%B1%D9%88",
            "https://www.daily.com/en/news/metro-opens"
        ], ignoreOrder: true);
        var en = news.Single(u => u.Element(Sm + "loc")!.Value.Contains("/en/", StringComparison.Ordinal)).Element(News + "news")!;
        en.Element(News + "publication")!.Element(News + "name")!.Value.ShouldBe("The Daily"); // its Google News name
        en.Element(News + "publication")!.Element(News + "language")!.Value.ShouldBe("en");
        en.Element(News + "title")!.Value.ShouldBe("Title p-new en");
        var ar = news.Single(u => u.Element(Sm + "loc")!.Value.Contains("ar.daily", StringComparison.Ordinal)).Element(News + "news")!;
        ar.Element(News + "publication")!.Element(News + "name")!.Value.ShouldBe("اليومية");
        // Reading stopped at the first post older than the window.
        _lists.Asked.Where(q => q.Kind == SiteListKind.All && q.Language == "en").Select(q => q.Page).ShouldBe([1]);
    }

    [Fact]
    public async Task The_news_sitemap_has_at_most_1000_posts()
    {
        for (var n = 0; n < 1_200; n++) Post($"n{n}", "en", $"/en/n/{n}", Now.AddMinutes(-n));

        var xml = await XmlAsync("sitemap-news.xml");

        xml.Root!.Elements(Sm + "url").Count().ShouldBe(SitemapXml.MaxNews);
    }

    [Theory]
    [InlineData("sitemap.xml")]
    [InlineData("sitemap-news.xml")]
    [InlineData("sitemap-pages.xml")]
    [InlineData("sitemap-posts-2026-12.xml")]
    [InlineData("llms.txt")]
    public async Task Where_the_environment_may_not_be_indexed_the_sitemaps_and_llms_txt_are_404(string path)
    {
        (await GetAsync(path, indexable: false)).Status.ShouldBe(ResultStatus.NotFound);
        _lists.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task Robots_names_the_index_and_the_news_sitemap()
    {
        var robots = (await GetAsync("robots.txt")).Value.Body;

        robots.ShouldContain("\nSitemap: https://www.daily.com/sitemap.xml\nSitemap: https://www.daily.com/sitemap-news.xml\n");
    }

    [Fact]
    public async Task The_lists_are_read_once_for_the_index_and_its_parts()
    {
        var services = Services();
        await GetAsync("sitemap.xml", services: services);
        var asked = _lists.Asked.Count;

        await GetAsync("sitemap-pages.xml", services: services);
        await GetAsync("sitemap-posts-2026-11.xml", services: services);

        _lists.Asked.Count.ShouldBe(asked);
    }

    [Fact]
    public async Task When_Content_does_not_answer_the_file_is_503()
    {
        _lists.Down = true;

        (await GetAsync("sitemap.xml")).Status.ShouldBe(ResultStatus.Unavailable);
        (await GetAsync("en/feed.xml")).Status.ShouldBe(ResultStatus.Unavailable);
    }

    [Fact]
    public async Task The_home_feed_has_every_post_of_the_language_with_its_image_and_summary()
    {
        var file = (await GetAsync("en/feed.xml")).Value;

        file.ContentType.ShouldBe("application/rss+xml; charset=utf-8");
        file.MaxAgeSeconds.ShouldBe(300);
        var channel = XDocument.Parse(file.Body).Root!.Element("channel")!;
        channel.Element("title")!.Value.ShouldBe("Daily");
        channel.Element("link")!.Value.ShouldBe("https://www.daily.com/en/");
        channel.Element("description")!.Value.ShouldBe("News of the day");
        var items = channel.Elements("item").ToList();
        items.Count.ShouldBe(6); // feeds are for readers: noindex and canonical-elsewhere posts stay
        items[0].Element("link")!.Value.ShouldBe("https://www.daily.com/en/news/metro-opens");
        items[0].Element("description")!.Value.ShouldBe("Summary p-new");
        items[0].Element(XNamespace.Get(FeedXml.MediaNs) + "content")!.Attribute("url")!.Value.ShouldBe("https://cdn.daily.com/p-new.webp");
        _lists.Asked.ShouldContain(q => q.PageSize == _options.FeedItems);
    }

    [Fact]
    public async Task The_public_address_gives_its_host_the_scheme_and_port_and_leaves_other_hosts()
    {
        _options.PublicBaseUrl = "http://{tenant}.localhost:5280/";
        var policy = Policy() with { Publication = new PublicationSettings(false, "Acme.localhost") };

        var channel = (await XmlAsync("en/feed.xml", policy)).Root!.Element("channel")!;
        channel.Element("link")!.Value.ShouldBe("http://acme.localhost:5280/en/");
        channel.Elements("item").First().Element("link")!.Value.ShouldBe("http://acme.localhost:5280/en/news/metro-opens");
        Locs(await XmlAsync("sitemap.xml", policy)).ShouldAllBe(l => l.StartsWith("http://acme.localhost:5280/sitemap-"));
        (await GetAsync("robots.txt", policy)).Value.Body.ShouldContain("Sitemap: http://acme.localhost:5280/sitemap.xml\n");
        var llms = (await GetAsync("llms.txt", policy)).Value.Body;
        llms.ShouldContain("(http://acme.localhost:5280/sitemap.xml)");
        llms.ShouldNotContain("https://acme.localhost", Case.Insensitive);

        // The Arabic edition is on a host of its own, which the setting says nothing about.
        (await XmlAsync("ar/feed.xml", policy)).Root!.Element("channel")!.Element("link")!.Value.ShouldBe("https://ar.daily.com/ar/");
    }

    [Fact]
    public async Task Section_and_tag_feeds_are_in_Atom_too_on_the_language_host()
    {
        var section = (await GetAsync("ar/sports/atom.xml")).Value;
        section.ContentType.ShouldBe("application/atom+xml; charset=utf-8");
        var atom = XDocument.Parse(section.Body).Root!;
        var a = XNamespace.Get(FeedXml.AtomNs);
        atom.Element(a + "id")!.Value.ShouldBe("https://ar.daily.com/ar/sports/atom.xml");
        atom.Element(a + "title")!.Value.ShouldBe("Sports – اليومية");
        atom.Elements(a + "entry").ShouldHaveSingleItem().Element(a + "id")!.Value.ShouldStartWith("https://ar.daily.com/ar/news/");

        var tag = XDocument.Parse((await GetAsync("en/tags/metro/feed.xml")).Value.Body).Root!.Element("channel")!;
        tag.Element("title")!.Value.ShouldBe("Metro – Daily");
        tag.Element("link")!.Value.ShouldBe("https://www.daily.com/en/tags/metro");
        tag.Element("description")!.Value.ShouldBe("The city's metro");
        tag.Elements("item").ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("fr/feed.xml")]            // not a language of the site
    [InlineData("en/nothing/feed.xml")]    // no such section
    [InlineData("en/tags/nothing/feed.xml")]
    [InlineData("en/a/b/feed.xml")]
    [InlineData("en//feed.xml")]
    [InlineData("feed.xml")]
    public async Task A_feed_of_nothing_is_404(string path) => (await GetAsync(path)).Status.ShouldBe(ResultStatus.NotFound);

    [Fact]
    public async Task Feeds_are_served_where_the_environment_may_not_be_indexed()
    {
        (await GetAsync("en/feed.xml", indexable: false)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Llms_txt_is_made_of_the_profile_sections_and_cornerstones_while_it_is_on()
    {
        var file = (await GetAsync("llms.txt")).Value;

        file.ContentType.ShouldBe("text/plain; charset=utf-8");
        file.Body.ShouldStartWith("# Daily\n\n> News of the day\n\nAlso known as TD.\n");
        file.Body.ShouldContain("## Sections (en)\n\n- [Sports](https://www.daily.com/en/sports): Games and scores\n");
        file.Body.ShouldContain("## Important posts (en)\n\n- [Title p-old en](https://www.daily.com/en/news/older): Summary p-old\n");
        file.Body.ShouldNotContain("Title p-new");
        file.Body.ShouldContain("- [Sitemap](https://www.daily.com/sitemap.xml)\n");
        file.Body.ShouldContain("- [RSS (ar)](https://ar.daily.com/ar/feed.xml)\n");

        (await GetAsync("llms.txt", Policy(llms: false))).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public void A_section_term_is_read_from_the_category_id()
    {
        SiteCatalog.SectionTerm("press1-12").ShouldBe("12");
        SiteCatalog.SectionTerm("12").ShouldBe("12");
        SiteCatalog.SectionTerm("sports").ShouldBe("sports");
        SiteCatalog.SectionTerm("my-press-7").ShouldBe("7");
        SiteCatalog.SectionTerm(" ").ShouldBeNull();
    }

    [Theory]
    [InlineData("sitemap-pages.xml", true)]
    [InlineData("sitemap-pages-2.xml", true)]
    [InlineData("sitemap-posts-2026-12.xml", true)]
    [InlineData("sitemap-posts-2026-12-12.xml", true)]
    [InlineData("sitemap-posts-2026-12-1.xml", false)]
    [InlineData("sitemap-posts-2026-12-0.xml", false)]
    [InlineData("sitemap-tournaments.xml", true)]
    [InlineData("sitemap-tournaments-2.xml", true)]
    [InlineData("sitemap-tournaments-1.xml", false)]
    [InlineData("sitemap-properties.xml", true)]
    [InlineData("sitemap-properties-2.xml", true)]
    [InlineData("sitemap-news.xml", false)]
    [InlineData("sitemap-posts.xml", false)]
    public void Part_paths(string path, bool part) => SitemapPlan.IsPart(path).ShouldBe(part);

    /// <summary>Module.Tournament's public list over some ids, newest first; records the pages asked for.</summary>
    private sealed class FakeTournaments(params int[] ids) : ISiteTournaments
    {
        public List<int> Asked { get; } = [];
        public List<int> MatchPagesAsked { get; } = [];
        public bool Down { get; set; }

        /// <summary>The match numbers of each tournament id (none: the module has no match list).</summary>
        public Dictionary<int, int[]> Matches { get; } = [];

        /// <summary>The team ids of each tournament id (none: the module does not give them).</summary>
        public Dictionary<int, int[]> Teams { get; } = [];

        public Task<SiteMatchPage> MatchesPageAsync(int page, int pageSize, CancellationToken ct)
        {
            MatchPagesAsked.Add(page);
            if (Down) throw new SiteListsUnavailableException("Tournament is down.");
            var rows = ids.Where(id => Matches.ContainsKey(id) || Teams.ContainsKey(id))
                .Select(id => new SiteTournamentMatches(id, Matches.GetValueOrDefault(id) ?? [], Teams.GetValueOrDefault(id))).ToList();
            return Task.FromResult(new SiteMatchPage(rows.Count, [.. rows.Skip((page - 1) * pageSize).Take(pageSize)]));
        }

        public Task<SiteTournamentPage> PageAsync(int page, int pageSize, CancellationToken ct)
        {
            Asked.Add(page);
            if (Down) throw new SiteListsUnavailableException("Tournament is down.");
            return Task.FromResult(new SiteTournamentPage(ids.Length, [.. ids.Skip((page - 1) * pageSize).Take(pageSize)]));
        }
    }

    /// <summary>Module.RealEstate's public feed over some entries; records the pages asked for.</summary>
    private sealed class FakeListings(IReadOnlyList<SiteListingEntry> items) : ISiteListings
    {
        public List<int> Asked { get; } = [];
        public bool Down { get; set; }

        public Task<SiteListingPage> PageAsync(int page, int pageSize, CancellationToken ct)
        {
            Asked.Add(page);
            if (Down) throw new SiteListsUnavailableException("RealEstate is down.");
            return Task.FromResult(new SiteListingPage(items.Count, [.. items.Skip((page - 1) * pageSize).Take(pageSize)]));
        }
    }

    /// <summary>Content's public lists over a list of posts, each with its language, section terms and concepts; records every page asked for.</summary>
    private sealed class FakeLists : ISiteLists
    {
        public List<(string Language, SiteListItem Item, string[] Terms, string[] Concepts)> Items { get; } = [];
        public Dictionary<string, SiteListSubject> Terms { get; } = [];
        public Dictionary<string, SiteListSubject> Concepts { get; } = [];
        public List<SiteListQuery> Asked { get; } = [];
        public bool Down { get; set; }
        public List<SiteListKindPage> Kinds { get; } = [];

        public Task<IReadOnlyList<SiteListKindPage>> KindsAsync(CancellationToken ct) =>
            Down ? throw new SiteListsUnavailableException("Content is down.") : Task.FromResult<IReadOnlyList<SiteListKindPage>>(Kinds);

        public Task<SiteListPage?> PageAsync(SiteListQuery query, CancellationToken ct)
        {
            Asked.Add(query);
            if (Down) throw new SiteListsUnavailableException("Content is down.");
            SiteListSubject? Find(Dictionary<string, SiteListSubject> all, string? key) =>
                key is null ? null : all.Values.FirstOrDefault(s => s.Id == key || s.Slug == key);
            SiteListSubject? term = null, concept = null;
            if (query.Kind == SiteListKind.Term && (term = Find(Terms, query.Subject)) is null) return Task.FromResult<SiteListPage?>(null);
            if (query.Kind == SiteListKind.Concept && (concept = Find(Concepts, query.Subject)) is null) return Task.FromResult<SiteListPage?>(null);
            var listed = Items.Where(i => i.Language == query.Language
                                          && (term is null || i.Terms.Contains(term.Id))
                                          && (concept is null || i.Concepts.Contains(concept.Id)))
                .OrderByDescending(i => i.Item.FirstPublishedAt).Select(i => i.Item).ToList();
            var page = listed.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
            return Task.FromResult<SiteListPage?>(new SiteListPage(query.Language, query.Page, query.PageSize, listed.Count, term, concept, page));
        }
    }
}
