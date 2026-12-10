using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using static soft.square.net.WebApi.Modules.Seo.Tests.Checks.TestPosts;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary>
/// Wave 6c in the check: the page is rendered with keyword links (from the post's concepts, as Keywords has them, and the
/// policy's linking settings) and with the display drafts when the studio asks.
/// </summary>
public class CheckLinksTests
{
    private readonly TestSources _sources = new() { Post = Good() };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly PostConcept Metro = new("101", "metro",
        [new PostConceptNames("en", "metro", ["metro line"]), new PostConceptNames("ar", "لمترو")], ["https://www.wikidata.org/wiki/Q1"]);

    private static readonly PostConcept Cairo = new("102", "cairo",
        [new PostConceptNames("en", "Cairo"), new PostConceptNames("ar", "القاهرة")], ["https://www.wikidata.org/wiki/Q85"]);

    private TestSources Naming(string culture, object? extra = null)
    {
        var values = GoodValues(culture).With(("keywords", new[] { "101" }), ("about", new[] { "102" }));
        if (extra is not null)
            foreach (var p in J(extra).EnumerateObject()) values[p.Name] = p.Value;
        _sources.Post = Post(values, GoodBody(culture));
        _sources.Concepts = new() { ["101"] = Metro, ["102"] = Cairo };
        return _sources;
    }

    [Fact]
    public async Task The_check_renders_keyword_links_once_each_with_the_policys_rel()
    {
        // Without tag pages, concepts link to their first sameAs.
        var policy = StarterPolicy.Create() with { Linking = LinkingSettings.Starter with { TagPrefix = null } };

        var result = (await Naming("en").Checker(policy).CheckAsync("42", null, null, Ct)).Value;

        result.Displays.ShouldBe("published");
        result.KeywordLinks.Select(l => (l.ConceptId, l.Text, l.Href, l.External)).ShouldBe(
        [
            ("101", "metro line", "https://www.wikidata.org/wiki/Q1", true), // the longest label first
            ("102", "cairo", "https://www.wikidata.org/wiki/Q85", true)
        ]);
    }

    [Fact]
    public async Task The_starter_policy_links_keywords_to_Sites_tag_pages()
    {
        var result = (await Naming("en").Checker().CheckAsync("42", null, null, Ct)).Value;

        result.KeywordLinks.Select(l => (l.ConceptId, l.Href, l.External)).ShouldBe([("101", "/tags/metro", false), ("102", "/tags/cairo", false)]);
    }

    [Fact]
    public async Task The_check_renders_Arabic_keyword_links_to_tag_pages_without_a_language_token()
    {
        var policy = StarterPolicy.Create() with { Linking = new LinkingSettings(true, 10, "nofollow", "/tag") };

        var result = (await Naming("ar").Checker(policy).CheckAsync("42", null, "ar", Ct)).Value;

        result.KeywordLinks.Select(l => (l.ConceptId, l.Text, l.Href, l.External)).ShouldBe(
        [
            ("101", "لمترو", "/tag/metro", false),
            ("102", "القاهرة", "/tag/cairo", false)
        ]);
    }

    [Fact]
    public async Task The_posts_switch_the_policy_and_its_exceptions_are_kept()
    {
        (await Naming("en", new { keywordLinks = false }).Checker().CheckAsync("42", null, null, Ct)).Value.KeywordLinks.ShouldBeEmpty();
        (await Naming("en", new { keywordLinkExceptions = new[] { "101" } }).Checker().CheckAsync("42", null, null, Ct)).Value
            .KeywordLinks.Select(l => l.ConceptId).ShouldBe(["102"]);

        var off = StarterPolicy.Create() with { Linking = new LinkingSettings(false, 10, "nofollow") };
        var sources = Naming("en");
        var reads = sources.ConceptReads;
        (await sources.Checker(off).CheckAsync("42", null, null, Ct)).Value.KeywordLinks.ShouldBeEmpty();
        sources.ConceptReads.ShouldBe(reads); // links off: Keywords is not asked
    }

    [Fact]
    public async Task Keywords_down_checks_without_keyword_links_and_says_so()
    {
        var sources = Naming("en");
        sources.KeywordsDown = true;

        var result = (await sources.Checker().CheckAsync("42", null, null, Ct)).Value;

        result.KeywordLinks.ShouldBeEmpty();
        result.Notes.ShouldContain("Keywords did not answer: the page was checked without keyword links.");
    }

    [Fact]
    public async Task The_studio_check_renders_with_display_drafts_and_is_never_kept()
    {
        var checker = _sources.Checker();

        var draft = (await checker.CheckAsync("42", null, null, Ct, "draft")).Value;
        draft.Displays.ShouldBe("draft");
        _sources.Resolved.ShouldNotBeEmpty();
        _sources.Resolved.ShouldAllBe(r => r.Draft);

        _sources.Resolved.Clear();
        (await checker.CheckAsync("42", null, null, Ct, "draft")).Value.Displays.ShouldBe("draft");
        _sources.PostReads.ShouldBe(2); // a draft check is never a kept answer
        _sources.Resolved.ShouldAllBe(r => r.Draft);

        _sources.Resolved.Clear();
        var published = (await checker.CheckAsync("42", null, null, Ct)).Value;
        published.Displays.ShouldBe("published");
        _sources.Resolved.ShouldNotBeEmpty();
        _sources.Resolved.ShouldAllBe(r => !r.Draft);
    }

    [Fact]
    public async Task A_studio_check_by_a_caller_without_display_drafts_uses_the_published_displays_not_a_503()
    {
        _sources.DraftsForbidden = true;
        var checker = _sources.Checker();

        var result = await checker.CheckAsync("42", null, null, Ct, "draft");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Displays.ShouldBe("published");
        result.Value.Notes.ShouldContain(n => n.Contains("display drafts"));
        _sources.Resolved.ShouldContain(r => !r.Draft);
        _sources.PostReads.ShouldBe(1);

        // not kept: the next published check is its own
        (await checker.CheckAsync("42", null, null, Ct)).Value.Notes.ShouldNotContain(n => n.Contains("display drafts"));
    }

    [Theory]
    [InlineData(null, "published")]
    [InlineData("", "published")]
    [InlineData("Published", "published")]
    [InlineData("draft", "draft")]
    [InlineData("drafts", "draft")]
    [InlineData("latest", null)]
    public void Displays_are_published_or_draft(string? asked, string? read) => PostChecker.DisplaysOf(asked).ShouldBe(read);

    [Fact]
    public async Task Other_displays_are_refused()
    {
        var result = await _sources.Checker().CheckAsync("42", null, null, Ct, "everything");
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task The_publish_check_always_uses_the_published_displays()
    {
        await new SeoPublishCheck(_sources.Checker()).CheckAsync(
            new soft.square.net.WebApi.Contracts.Publishing.PublishCheckRequest("42", 3, []), Ct);
        _sources.Resolved.ShouldNotBeEmpty();
        _sources.Resolved.ShouldAllBe(r => !r.Draft);
    }

    [Fact]
    public async Task The_concepts_are_read_from_every_keyword_value_with_how_they_are_named()
    {
        var sources = Naming("en");
        await sources.Checker().CheckAsync("42", null, null, Ct);
        var catalog = TestPosts.Catalog();
        var tree = PostLanguage.Of(sources.Post!, null)!.Tree;
        var named = PostChecker.NamedConcepts(tree, catalog);
        named.Keys.ShouldBe(["101", "102"]);
        named["101"].ShouldBe(["keywords"]);
        named["102"].ShouldBe(["about"]);
    }
}
