using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Nodes;

namespace soft.square.net.Seo.Linking.Rendering.Tests;

/// <summary>The <c>seo.related</c> display node, placed in a post's display and rendered by the real renderer.</summary>
public sealed class RelatedPostsNodeTests
{
    private sealed class Source(params RelatedPost[] posts) : IRelatedPostSource
    {
        public List<RelatedPostsQuery> Asked { get; } = [];

        public Task<IReadOnlyList<RelatedPost>> RelatedAsync(RelatedPostsQuery query, CancellationToken ct)
        {
            Asked.Add(query);
            return Task.FromResult<IReadOnlyList<RelatedPost>>(posts);
        }
    }

    private const string ReadMore = """{ "kind": "seo.related", "id": "rel", "options": { "limit": 2 }, "label": { "en": "Read more" } }""";

    private static RenderCatalog WithRelated(string node = ReadMore)
    {
        var catalog = Pages.Catalog();
        catalog.Add("post.news", 1, "full", Pages.Display("full",
            """{ "kind": "stack", "id": "page", "children": [ { "kind": "children", "id": "body" }, """ + node + " ] }"));
        return catalog;
    }

    private static RelatedPost Item(string id, string title, string? url = null, bool pinned = false) =>
        new(id, "pub-" + id, title, url ?? $"/news/{id}", null, pinned, ["q1"]);

    [Fact]
    public void Lists_the_sources_posts_with_the_nodes_label_and_limit_and_asks_with_the_posts_values()
    {
        var source = new Source(Item("7", "Line 3 reopens", pinned: true), Item("8", "Cairo Metro fares"), Item("9", "A third"));
        using var services = Pages.Services(s => s.AddSingleton<IRelatedPostSource>(source));
        services.GetRequiredService<SeoRenderScope>().PostId = "42";

        var html = Pages.Render(Pages.News("en", new { relatedPinned = new[] { "7" }, relatedHidden = new[] { "5", "6" } }), services, "en", WithRelated()).Html;

        var aside = Pages.Body(html).QuerySelector("aside.seo-related").ShouldNotBeNull();
        aside.GetAttribute("data-keyword-links").ShouldBe("off");
        aside.QuerySelector(".seo-related-title")!.TextContent.ShouldBe("Read more");
        aside.QuerySelectorAll("a.seo-related-link").Select(a => (a.TextContent, a.GetAttribute("href")))
            .ShouldBe([("Line 3 reopens", "/news/7"), ("Cairo Metro fares", "/news/8")]);
        aside.QuerySelectorAll("h1, h2, h3, h4").Length.ShouldBe(0); // the page's outline is untouched

        var asked = source.Asked.ShouldHaveSingleItem();
        asked.PostId.ShouldBe("42");
        asked.Concepts.ShouldBe(["q1", "q2"]);
        asked.Pinned.ShouldBe(["7"]);
        asked.Hidden.ShouldBe(["5", "6"]);
        asked.Limit.ShouldBe(2);
        asked.Culture.ShouldBe("en");
    }

    [Fact]
    public void In_Arabic_the_default_title_is_Arabic_and_keyword_links_stay_out_of_the_list()
    {
        var source = new Source(Item("7", "مترو القاهرة يمدد ساعات العمل"));
        using var services = Pages.Services(s => s.AddSingleton<IRelatedPostSource>(source));
        services.GetRequiredService<SeoRenderScope>().KeywordLinks = KeywordLinkRequests.For("ar", [Pages.Metro], Pages.Linking("/tag"));

        var html = Pages.Render(Pages.News("ar"), services, "ar", WithRelated("""{ "kind": "seo.related", "id": "rel" }""")).Html;

        var aside = Pages.Body(html).QuerySelector("aside.seo-related").ShouldNotBeNull();
        aside.QuerySelector(".seo-related-title")!.TextContent.ShouldBe("اقرأ أيضًا");
        aside.QuerySelectorAll("a.keyword-link").Length.ShouldBe(0);
        Pages.KeywordLinks(html).Count.ShouldBe(1); // in the body
        source.Asked.Single().Limit.ShouldBe(RelatedPostsQuery.DefaultLimit);
    }

    [Fact]
    public void Writes_nothing_without_posts_or_a_source_and_takes_the_hosts_list_first()
    {
        using (var none = Pages.Services())
            Pages.Body(Pages.Render(Pages.News("en"), none, "en", WithRelated()).Html).QuerySelector("aside.seo-related").ShouldBeNull();

        var empty = new Source();
        using (var services = Pages.Services(s => s.AddSingleton<IRelatedPostSource>(empty)))
            Pages.Body(Pages.Render(Pages.News("en"), services, "en", WithRelated()).Html).QuerySelector("aside.seo-related").ShouldBeNull();

        var source = new Source(Item("1", "From the source"));
        using (var services = Pages.Services(s => s.AddSingleton<IRelatedPostSource>(source)))
        {
            services.GetRequiredService<SeoRenderScope>().Related = [Item("2", "Fetched by the host"), Item("3", "No address", url: "")];
            var html = Pages.Render(Pages.News("en"), services, "en", WithRelated()).Html;
            Pages.Body(html).QuerySelectorAll("a.seo-related-link").Select(a => a.TextContent).ShouldBe(["Fetched by the host"]);
            source.Asked.ShouldBeEmpty();
        }
    }

    [Fact]
    public void The_node_is_registered_by_the_assembly()
    {
        DisplayNodeRegistry.From(typeof(RelatedPostsNode).Assembly).Find(RelatedPostsNode.Kind).ShouldNotBeNull().Title.ShouldBe("Related posts");
    }

    [Fact]
    public void The_query_string_names_every_part_escaped()
    {
        new RelatedPostsQuery("42", ["q1", "مصر"], ["7"], ["5"], "cat 1", 3, "ar").ToQueryString()
            .ShouldBe("post=42&concept=q1&concept=%D9%85%D8%B5%D8%B1&pinned=7&hidden=5&section=cat%201&limit=3&culture=ar");
    }
}
