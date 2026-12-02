using soft.square.net.DynamicFields.Rendering;

namespace soft.square.net.Seo.Linking.Rendering.Tests;

/// <summary>Seo.Linking in DynamicFields' body hook, through the real renderer, in English and Arabic.</summary>
public sealed class KeywordLinkProcessorTests
{
    private static (string Html, SeoRenderScope Scope) Render(string culture, KeywordLinkRequest? request, object? extra = null)
    {
        using var services = Pages.Services();
        var scope = services.GetRequiredService<SeoRenderScope>();
        scope.KeywordLinks = request;
        return (Pages.Render(Pages.News(culture, extra), services, culture).Html, scope);
    }

    private static KeywordLinkRequest Request(string culture, PostLinking? linking = null, object? values = null) =>
        KeywordLinkRequests.For(culture, [Pages.Metro, Pages.Egypt], linking ?? Pages.Linking(), values is null ? default : Pages.J(values))!;

    [Fact]
    public void Links_each_concept_once_in_the_running_text_to_its_sameAs_with_nofollow()
    {
        var (html, scope) = Render("en", Request("en"));

        var links = Pages.KeywordLinks(html);
        links.Select(a => a.TextContent).ShouldBe(["Cairo Metro", "Egypt"]);
        links.Select(a => a.GetAttribute("href")).ShouldBe(["https://www.wikidata.org/wiki/Q1", "https://www.wikidata.org/wiki/Q79"]);
        links.ShouldAllBe(a => a.GetAttribute("rel") == "nofollow");
        links.ShouldAllBe(a => a.Closest("[data-df-field]")!.GetAttribute("data-df-field") == "block.paragraph");
        // Never in the heading or the quotation, though they come first on the page.
        Pages.Body(html).QuerySelectorAll("h1 a, h2 a, h3 a, blockquote a.keyword-link").Length.ShouldBe(0);
        scope.LinksAdded.Select(l => l.ConceptId).ShouldBe(["q1", "q2"]);
        scope.LinksAdded.ShouldAllBe(l => l.External);
    }

    [Fact]
    public void Links_Arabic_with_proclitics_once_and_to_tag_pages_without_a_language_token()
    {
        var (html, _) = Render("ar", Request("ar", Pages.Linking("/tag")));

        var links = Pages.KeywordLinks(html);
        links.Select(a => a.TextContent).ShouldBe(["مترو القاهرة", "مصر"]);
        links.Select(a => a.GetAttribute("href")).ShouldBe(["/tag/cairo-metro", "/tag/egypt"]);
        links.ShouldAllBe(a => a.GetAttribute("rel") == null); // the site's own pages
        links.ShouldAllBe(a => !a.GetAttribute("href")!.StartsWith("/ar/", StringComparison.Ordinal));
        // The later "بمصر" stays unlinked: first occurrence only.
        Pages.Body(html).QuerySelector("[data-df-id=p2]")?.QuerySelectorAll("a.keyword-link").Length.ShouldBe(0);
        links.Count(a => a.TextContent == "مصر").ShouldBe(1);
    }

    [Fact]
    public void The_posts_own_links_count_first_against_the_limit()
    {
        var (html, _) = Render("en", Request("en", Pages.Linking(maxLinks: 2)));
        Pages.KeywordLinks(html).Select(a => a.TextContent).ShouldBe(["Cairo Metro"]); // 2 minus the post's own link
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_posts_switch_and_exceptions_are_kept(string culture)
    {
        Pages.KeywordLinks(Render(culture, Request(culture, values: new { keywordLinks = false }), new { keywordLinks = false }).Html).ShouldBeEmpty();

        var html = Render(culture, Request(culture, values: new { keywordLinkExceptions = new[] { "q1" } })).Html;
        Pages.KeywordLinks(html).Select(a => a.GetAttribute("data-concept-id")).ShouldBe(["q2"]);
    }

    [Fact]
    public void Without_a_request_nothing_is_linked_and_a_render_may_bring_its_own()
    {
        Pages.KeywordLinks(Render("en", null).Html).ShouldBeEmpty();

        using var services = Pages.Services();
        var html = Pages.Render(Pages.News("en"), services, "en", hooks: [new KeywordLinkProcessor(Request("en"))]).Html;
        Pages.KeywordLinks(html).Count.ShouldBe(2);
    }

    [Fact]
    public void Each_render_has_its_own_session()
    {
        using var services = Pages.Services();
        services.GetRequiredService<SeoRenderScope>().KeywordLinks = Request("en");
        var first = Pages.Render(Pages.News("en"), services, "en").Html;
        var second = Pages.Render(Pages.News("en"), services, "en").Html;
        Pages.KeywordLinks(first).Count.ShouldBe(2);
        Pages.KeywordLinks(second).Count.ShouldBe(2);
    }

    [Fact]
    public void Own_links_are_counted_in_every_value_of_the_post()
    {
        KeywordLinkProcessor.OwnLinks(Pages.News("en")).ShouldBe(1);
        KeywordLinkProcessor.OwnLinks(Pages.News("en", new { description = "<p><a href=\"/a\">a</a> <a class=\"keyword-link\" href=\"/b\">b</a></p>" })).ShouldBe(2);
    }

    [Fact]
    public void It_runs_late()
    {
        IRichTextProcessor processor = new KeywordLinkProcessor(new SeoRenderScope());
        processor.Order.ShouldBe(KeywordLinkProcessor.RunOrder);
    }
}
