using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Seo.Linking.Rendering.Tests;

/// <summary>Posts and fields like DynamicFields' starters (a news post with keywords, paragraphs, headings and quotes), in English and Arabic.</summary>
internal static class Pages
{
    private static RenderProperty P(string key, PropertyKind kind, string? schema = null, bool multiple = false) => new(key, key, kind, multiple, schema);

    public static RenderCatalog Catalog() => new RenderCatalog()
        .Add(new RenderField("post.news", 1, "News", "NewsArticle",
            [P("headline", PropertyKind.Text, "headline"), P("description", PropertyKind.Text, "description"),
             P("keywords", PropertyKind.Keyword, "keywords", true), P("about", PropertyKind.Keyword, "about", true)],
            [new RenderChildRule("block.paragraph", 1), new RenderChildRule("block.heading", 1), new RenderChildRule("block.quote", 1)],
            CanBeRoot: true))
        .Add(new RenderField("block.paragraph", 1, "Paragraph", "WebPageElement", [P("text", PropertyKind.RichText, "text")]))
        .Add(new RenderField("block.heading", 1, "Heading", "WebPageElement", [P("text", PropertyKind.Text, "headline")]))
        .Add(new RenderField("block.quote", 1, "Quote", "Quotation", [P("text", PropertyKind.RichText, "text")]));

    public static JsonElement J(object value) => JsonSerializer.SerializeToElement(value, RenderJson.Options);

    public static RenderContent Block(string field, string id, string text) => new(field, 1, J(new { text }), NodeId: id);

    /// <summary>A news post naming "Cairo Metro" (q1) and "Egypt" (q2) in a heading, a quote, and three paragraphs.</summary>
    public static RenderContent News(string culture, object? extra = null)
    {
        var ar = culture == "ar";
        var metro = ar ? "مترو القاهرة" : "Cairo Metro";
        var egypt = ar ? "مصر" : "Egypt";
        var values = new Dictionary<string, object?>
        {
            ["headline"] = ar ? $"افتتاح الخط الرابع في {metro}" : $"{metro} opens Line 4",
            ["keywords"] = new[] { "q1", "q2" },
            ["inLanguage"] = culture
        };
        if (extra is not null)
            foreach (var p in J(extra).EnumerateObject()) values[p.Name] = p.Value;
        return new RenderContent("post.news", 1, J(values), Children:
        [
            Block("block.heading", "h", metro),
            Block("block.quote", "q", $"<p>{metro}</p>"),
            Block("block.paragraph", "p1", ar ? $"<p>افتتح {metro} الخط الرابع في {egypt}، و{metro} يتوسع.</p>" : $"<p>The {metro} opened Line 4 in {egypt}; the {metro} grows.</p>"),
            Block("block.paragraph", "p2", ar ? $"<p>ثم ب{egypt} و<a href=\"/news/old\">قصة سابقة</a>.</p>" : $"<p>Then {egypt} again and <a href=\"/news/old\">an older story</a>.</p>")
        ], NodeId: "post");
    }

    public static PostConcept Metro { get; } = new("q1", "cairo-metro",
        [new PostConceptNames("en", "Cairo Metro", ["Metro"]), new PostConceptNames("ar", "مترو القاهرة")],
        ["https://www.wikidata.org/wiki/Q1"], ["keywords"]);

    public static PostConcept Egypt { get; } = new("q2", "egypt",
        [new PostConceptNames("en", "Egypt"), new PostConceptNames("ar", "مصر")],
        ["https://www.wikidata.org/wiki/Q79"], ["about"]);

    public static PostLinking Linking(string? tagPrefix = null, int maxLinks = 10) => new(true, maxLinks, "nofollow", tagPrefix, [], 7);

    public static RenderedDisplay Render(RenderContent content, IServiceProvider services, string culture, RenderCatalog? catalog = null,
        IReadOnlyList<IRichTextProcessor>? hooks = null) =>
        new DisplayPageRenderer(services, NullLoggerFactory.Instance)
            .RenderAsync(new DisplayRenderRequest(content, catalog ?? Catalog(), "full", Device.Default, culture, RenderMode.Page,
                RenderSources.Empty, new PageInfo { Url = "https://example.test/news/line-4" }, RichText: hooks)).GetAwaiter().GetResult();

    public static ServiceProvider Services(Action<IServiceCollection>? more = null)
    {
        var services = new ServiceCollection().AddLogging().AddSeoRendering();
        more?.Invoke(services);
        return services.BuildServiceProvider();
    }

    public static IElement Body(string html) => new HtmlParser().ParseDocument(html).Body!;

    public static List<IElement> KeywordLinks(string html) => [.. Body(html).QuerySelectorAll("a.keyword-link")];

    /// <summary>A display whose tree is the JSON given.</summary>
    public static ResolvedDisplay Display(string key, string tree) =>
        new(key, 1, null, null, new DisplayTrees(JsonSerializer.Deserialize<DisplayNode>(tree, RenderJson.Options)!));
}
