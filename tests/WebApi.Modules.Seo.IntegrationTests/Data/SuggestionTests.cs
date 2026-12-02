using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;
using static soft.square.net.WebApi.Modules.Seo.Tests.Checks.TestPosts;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;

/// <summary>
/// Wave 7b through the real DbContext: the keyword suggestions (the three cheap sources over the index of published
/// posts, merged, kept per version, dismissed per post, the platform's other sources), link suggestions with
/// cornerstones first, and the orphan report. English and Arabic.
/// </summary>
public sealed class SuggestionTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private readonly SeoDatabase _database = new();
    private readonly TestSources _sources = new() { Post = Good() with { PrimaryCategoryId = "local" } };
    private readonly TestDirectory _directory = TestDirectory.Cairo().Add("105", "Transport", "Thing", "النقل").Add("106", "Kamel al-Wazir", "Person", "كامل الوزير");
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly ITenantContext _tenant = Substitute.For<ITenantContext>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();

    public SuggestionTests()
    {
        _tenant.TenantId.Returns("acme");
        _access.UserId.Returns("u-1");
    }

    public void Dispose()
    {
        _cache.Dispose();
        _database.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- The index of published posts ----

    /// <summary>Publishes posts in the index: id, section, concepts, English and Arabic titles; newer ids are newer.</summary>
    private async Task IndexAsync(params (int Id, string? Section, string[] Concepts, string Title, string ArabicTitle)[] posts)
    {
        await using var db = _database.For("acme");
        foreach (var (id, section, concepts, title, arabic) in posts)
        {
            var post = new IndexedPost(id, $"p{id}");
            post.Update(1, "post.news", title, section, Now.AddDays(id - 100), Now, false, Now);
            db.IndexedPosts.Add(post);
            db.IndexedPages.Add(new IndexedPage(id, "en", $"/news/post-{id}", title));
            db.IndexedPages.Add(new IndexedPage(id, "ar", $"/ar/news/post-{id}", arabic));
            foreach (var c in concepts) db.IndexedConcepts.Add(new IndexedConcept(id, c, "keywords"));
        }
        await db.SaveChangesAsync(Ct);
    }

    private async Task LinkAsync(int from, int to)
    {
        await using var db = _database.For("acme");
        var link = new PostLink(from, "en", $"/news/post-{to}", $"/news/post-{to}", "read", false, null, null, Now);
        link.PointTo(to);
        db.Links.Add(link);
        await db.SaveChangesAsync(Ct);
    }

    private async Task CornerstoneAsync(int id)
    {
        await using var db = _database.For("acme");
        db.Cornerstones.Add(new Cornerstone(id, Cornerstone.FromEditor, "u-1", Now));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Four local posts naming Cairo and Transport (and the minister once), one on the metro elsewhere.</summary>
    private Task SeedAsync() => IndexAsync(
        (1, "local", ["102", "105"], "Fares rise on Cairo buses", "ارتفاع أجرة حافلات القاهرة"),
        (2, "local", ["102", "105", "106"], "The minister visits Cairo depots", "الوزير يزور مستودعات القاهرة"),
        (3, "local", ["102", "105"], "Cairo traffic plan", "خطة مرور القاهرة"),
        (4, "local", ["103"], "Giza road works", "أعمال طرق الجيزة"),
        (5, "economy", ["101"], "Metro tickets go digital", "تذاكر المترو رقمية"));

    // ---- The service, as one request ----

    private async Task<T> AsAsync<T>(Func<KeywordSuggestionService, Task<T>> act, IServiceProvider? host = null)
    {
        await using var db = _database.For("acme");
        var checker = _sources.Checker(cache: new MemoryCache(new MemoryCacheOptions()), directory: _directory);
        var inputs = new SuggestionInputs(checker, _cache, _tenant, _access);
        var graph = new LinkGraphStore(db);
        var names = new ConceptNames(_directory, _sources);
        IKeywordSuggester[] own = [new TextMatchSuggester(inputs, _directory), new UsedTogetherSuggester(inputs, graph, names), new SectionSuggester(inputs, graph, names)];
        var service = new KeywordSuggestionService(checker, inputs, new SuggestionStore(db), own, host ?? new ServiceCollection().BuildServiceProvider(),
            _access, TimeProvider.System, NullLogger<KeywordSuggestionService>.Instance);
        return await act(service);
    }

    private Task<Result<PostSuggestionsDto>> GetAsync(string? culture = null) => AsAsync(s => s.SuggestAsync("42", culture, false, Ct));

    private void Naming(params string[] concepts) =>
        _sources.Post = Post(GoodValues().With(("keywords", concepts)), GoodBody()) with { PrimaryCategoryId = "local" };

    // ---- Keyword suggestions ----

    [Fact]
    public async Task The_cheap_sources_are_merged_with_their_reasons_and_kept_for_the_version()
    {
        await SeedAsync();
        Naming("102"); // the post carries Cairo already

        var answer = (await GetAsync()).Value;

        answer.Suggestions.Select(s => (s.ConceptId, s.Score, s.Value)).ShouldBe(
        [
            ("101", 1.0, "about"),      // the metro line: headline, first paragraph, twenty times
            ("105", 0.883, "keywords"), // used with Cairo in 3 posts (0.75), in 3 of the 4 local posts (0.45), in the description (0.15)
            ("103", 0.15, "keywords"),  // Giza and New Cairo: only in the description
            ("104", 0.15, "keywords")
        ]);
        var transport = answer.Suggestions[1];
        transport.Reasons.ShouldBe(["Used with Cairo in 3 posts", "Used in 3 of the last 4 posts in this section", "In the description"]);
        transport.Sources.ShouldBe(["seo.together", "seo.section", "seo.text"]);
        answer.Suggestions[0].Reasons.ShouldBe(["In the headline", "In the first paragraph", "20 times in the body"]);
        answer.Suggestions[2].Fits.ShouldBe(["mentions"]); // a city: the kind has no mentions value, so it goes in keywords
        answer.Sources.Select(s => (s.Key, s.Answered)).ShouldBe([("seo.text", true), ("seo.together", true), ("seo.section", true)]);
        answer.Values.Select(v => (v.Key, v.Fits)).ShouldBe([("keywords", "keywords"), ("about", "about")]);
        (answer.Version, answer.Culture).ShouldBe((3, "en"));

        // Kept: the same version reads the kept answers, the sources are not asked again.
        var reads = _directory.Reads;
        (await GetAsync()).Value.Suggestions.Count.ShouldBe(4);
        _directory.Reads.ShouldBe(reads);

        // A new version asks them again.
        _sources.Post = _sources.Post! with { Version = 4 };
        (await GetAsync()).Value.Version.ShouldBe(4);
        _directory.Reads.ShouldBeGreaterThan(reads);
    }

    [Fact]
    public async Task A_dismissed_suggestion_is_left_out_on_that_post_until_it_is_restored()
    {
        await SeedAsync();
        Naming("102");
        await GetAsync();

        var dismissed = (await AsAsync(s => s.DismissAsync("42", "105", null, Ct))).Value;
        (dismissed.Key, dismissed.ConceptId, dismissed.By).ShouldBe(("105", "105", "u-1"));
        (await AsAsync(s => s.DismissAsync("42", "105", null, Ct))).IsSuccess.ShouldBeTrue(); // twice is once
        (await AsAsync(s => s.DismissAsync("42", null, "New  Capital", Ct))).Value.Key.ShouldBe("name:new capital");

        var answer = (await GetAsync()).Value;
        answer.Suggestions.Select(s => s.ConceptId).ShouldNotContain("105");
        answer.Dismissed.Select(d => d.Key).ShouldBe(["105", "name:new capital"]);

        (await AsAsync(async s => await s.RestoreAsync("42", "105", null, Ct))).IsSuccess.ShouldBeTrue();
        (await GetAsync()).Value.Suggestions.Select(s => s.ConceptId).ShouldContain("105");
        (await AsAsync(async s => await s.RestoreAsync("42", "105", null, Ct))).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task Dismissing_needs_the_right_to_edit_the_post_and_reading_needs_the_right_to_read_it()
    {
        _sources.Post = Good() with { Actions = new SourceActions(EditValues: false, Translate: false) };
        (await AsAsync(s => s.DismissAsync("42", "105", null, Ct))).Status.ShouldBe(ResultStatus.Forbidden);
        (await AsAsync(s => s.SuggestAsync("42", null, true, Ct))).Status.ShouldBe(ResultStatus.Forbidden); // asking AI needs it too
        (await GetAsync()).IsSuccess.ShouldBeTrue(); // reading does not

        (await AsAsync(s => s.SuggestAsync("7", null, false, Ct))).Status.ShouldBe(ResultStatus.NotFound);
        (await AsAsync(s => s.DismissAsync("42", null, null, Ct))).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task Arabic_posts_get_Arabic_reasons()
    {
        await SeedAsync();
        _sources.Post = Post(GoodValues("ar").With(("keywords", new[] { "102" })), GoodBody("ar")) with { PrimaryCategoryId = "local" };
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ar");
        try
        {
            var answer = (await GetAsync("ar")).Value;

            var metro = answer.Suggestions.Single(s => s.ConceptId == "101");
            metro.Reasons.ShouldBe(["في العنوان", "في الفقرة الأولى", "20 مرات في النص"]);
            answer.Suggestions.Single(s => s.ConceptId == "105").Reasons.ShouldBe(
                ["استُخدم مع Cairo في 3 منشورات", "استُخدم في 3 من آخر 4 منشورًا في هذا القسم", "في الوصف"]);
            answer.Culture.ShouldBe("ar");
        }
        finally { CultureInfo.CurrentUICulture = before; }

        // Reasons are kept per language of the reader: an English reader gets English ones.
        (await GetAsync("ar")).Value.Suggestions.Single(s => s.ConceptId == "101").Reasons[0].ShouldBe("In the headline");
    }

    [Fact]
    public async Task The_platforms_sources_are_asked_and_an_AI_name_comes_back_new()
    {
        await SeedAsync();
        Naming("102");
        KeywordSuggestionRequest? asked = null;
        var host = Substitute.For<IKeywordSuggesters>();
        host.SuggestAsync(Arg.Do<KeywordSuggestionRequest>(r => asked = r), Arg.Any<CancellationToken>()).Returns(
        [
            new ProviderAnswer<IReadOnlyList<KeywordSuggestion>>("seo", "seo.text")
            {
                Result = [new KeywordSuggestion(0.9) { ConceptId = "101", Name = "Metro", Fits = ["about"], Reasons = ["In the headline"] }]
            },
            new ProviderAnswer<IReadOnlyList<KeywordSuggestion>>("ai", "ai")
            {
                Result = [new KeywordSuggestion(0.8) { Name = "Line 4", Type = "Thing", Fits = ["about"], Reasons = ["The post's main subject"] },
                    new KeywordSuggestion(0.5) { Name = "metro", Fits = ["keywords"], Reasons = ["Named by the AI"] }]
            },
            new ProviderAnswer<IReadOnlyList<KeywordSuggestion>>("trends", "seo.trends") { Problem = "Not reachable" }
        ]);
        var services = new ServiceCollection().AddSingleton(host).BuildServiceProvider();

        var answer = (await AsAsync(s => s.SuggestAsync("42", null, true, Ct), services)).Value;

        asked!.OnRequest.ShouldBeTrue();
        (asked.PostId, asked.Version, asked.Culture).ShouldBe(("42", 3, "en"));
        asked.Chosen.ShouldBe(["102"]);
        answer.Suggestions.Select(s => (s.ConceptId, s.Name, s.IsNew, s.Score)).ShouldBe(
        [
            ("101", "Metro", false, 0.95), // the AI's "metro" is the concept
            (null, "Line 4", true, 0.8)
        ]);
        answer.Sources.Single(s => s.Key == "seo.trends").Problem.ShouldBe("Not reachable");

        // Kept for the version: reading again without asking shows the AI's too.
        (await AsAsync(s => s.SuggestAsync("42", null, false, Ct), services)).Value.Suggestions.Count.ShouldBe(2);
        await host.Received(1).SuggestAsync(Arg.Any<KeywordSuggestionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_source_that_fails_is_reported_and_the_others_still_answer()
    {
        await SeedAsync();
        Naming("102");
        _directory.Down = true;
        _sources.Concepts["102"] = new PostConcept("102", "cairo", [new PostConceptNames("en", "Cairo")], null);
        _sources.Concepts["105"] = new PostConcept("105", "transport", [new PostConceptNames("en", "Transport")], null);

        var answer = (await GetAsync()).Value;

        answer.Sources.Single(s => s.Key == "seo.text").Problem!.ShouldContain("Keywords did not answer");
        answer.Suggestions.Select(s => s.ConceptId).ShouldContain("105"); // used together and section names come from Keywords one by one
    }

    // ---- Link suggestions and the orphan report ----

    private async Task<IReadOnlyList<LinkSuggestionDto>> SuggestLinksAsync(LinkSuggestionsQuery query)
    {
        await using var db = _database.For("acme");
        return (await new LinkSuggestionsHandler(new LinkGraphStore(db)).Handle(query, Ct)).Value;
    }

    [Fact]
    public async Task Link_suggestions_put_cornerstones_first_then_shared_concepts_title_match_and_the_newest()
    {
        await SeedAsync();
        await CornerstoneAsync(1);
        await LinkAsync(3, 2); // post 3 already links to post 2

        var en = await SuggestLinksAsync(new LinkSuggestionsQuery(3, "traffic", ["102", "105", "106"], "en"));

        en.Select(s => (s.PostId, s.Cornerstone, s.Shared.Count, s.TitleMatch)).ShouldBe(
        [
            (1, true, 2, false) // the cornerstone first; post 2 is linked already, post 3 is the post itself
        ]);
        en[0].Reasons.ShouldBe(["Cornerstone", "Shares 2 concepts"]);
        en[0].Path.ShouldBe("/news/post-1");

        var title = await SuggestLinksAsync(new LinkSuggestionsQuery(null, "road works", [], "en"));
        title.Select(s => (s.PostId, s.TitleMatch)).ShouldBe([(4, true)]); // found by its title alone
    }

    [Fact]
    public async Task Arabic_link_suggestions_match_titles_with_proclitics_and_give_the_Arabic_page()
    {
        await SeedAsync();

        var ar = await SuggestLinksAsync(new LinkSuggestionsQuery(null, "القاهرة", ["105"], "ar"));

        ar.Select(s => (s.PostId, s.TitleMatch)).ShouldBe([(3, true), (2, true), (1, true)]); // all name Transport and Cairo; newest first
        ar[0].Path.ShouldBe("/ar/news/post-3");
        ar[0].Title.ShouldBe("خطة مرور القاهرة");
        (await SuggestLinksAsync(new LinkSuggestionsQuery(null, null, [], "ar"))).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_orphan_report_lists_posts_nothing_links_to_newest_first_with_posts_that_could_link_there()
    {
        await SeedAsync();
        await LinkAsync(1, 2);
        await LinkAsync(3, 3); // a link to itself does not count
        await CornerstoneAsync(5);

        await using var db = _database.For("acme");
        var handler = new OrphanReportHandler(new LinkGraphStore(db), Options.Create(new SeoOptions()));
        var report = (await handler.Handle(new OrphanReportQuery(1, 3, "en"), Ct)).Value;

        report.Total.ShouldBe(4); // all but post 2
        report.Items.Select(o => (o.PostId, o.Cornerstone)).ShouldBe([(5, true), (4, false), (3, false)]);
        report.Items[2].CouldLinkHere.Select(c => (c.PostId, c.Shared)).ShouldBe([(2, 2), (1, 2)]);
        report.Items[0].CouldLinkHere.ShouldBeEmpty(); // nothing else names the metro

        var second = (await handler.Handle(new OrphanReportQuery(2, 3, "ar"), Ct)).Value;
        second.Items.Select(o => (o.PostId, o.Title, o.Path)).ShouldBe([(1, "ارتفاع أجرة حافلات القاهرة", "/ar/news/post-1")]);
        (await handler.Handle(new OrphanReportQuery(0, 3), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }
}
