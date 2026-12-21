using System.Text.Json;
using Ardalis.Specification;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;
using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Tests.Checks;

/// <summary>
/// Posts to check, made like DynamicFields' starter fields (post.news, post.article and the blocks, with the SEO values
/// of the <c>seo</c> group), in English and Arabic, and the images Storage knows. Shared by the unit and the integration
/// tests (linked).
/// </summary>
public static class TestPosts
{
    public static readonly string[] Blocks = ["block.heading", "block.paragraph", "block.image", "block.video", "block.gallery", "block.section"];

    private static RenderProperty P(string key, PropertyKind kind, string? schema = null) => new(key, key, kind, false, schema);

    private static RenderField Post(string key, string schemaType) => new(key, 1, key, schemaType,
    [
        P("headline", PropertyKind.Text, "headline"),
        P("description", PropertyKind.Text, "description"),
        P("image", PropertyKind.Asset, "image"),
        P("imageAlt", PropertyKind.Text),
        P("author", PropertyKind.Text, "author"),
        P("datePublished", PropertyKind.DateTime, "datePublished"),
        P("seoTitle", PropertyKind.Text), P("ogTitle", PropertyKind.Text), P("ogDescription", PropertyKind.Text), P("ogImage", PropertyKind.Asset),
        P("xTitle", PropertyKind.Text), P("xDescription", PropertyKind.Text), P("xImage", PropertyKind.Asset),
        new RenderProperty("keywords", "keywords", PropertyKind.Keyword, true, "keywords"),
        new RenderProperty("about", "about", PropertyKind.Keyword, true, "about")
    ], [.. Blocks.Where(b => b != "block.section").Select(b => new RenderChildRule(b, 1))], CanBeRoot: true, UrlPrefix: "news");

    /// <summary>Every field at version 1.</summary>
    public static RenderCatalog Catalog()
    {
        var catalog = new RenderCatalog();
        catalog.Add(Post("post.news", "NewsArticle"));
        catalog.Add(Post("post.article", "Article"));
        catalog.Add(Post("post.photo-story", "Article"));
        catalog.Add(new RenderField("block.heading", 1, "Heading", "WebPageElement", [P("text", PropertyKind.Text, "headline")]));
        catalog.Add(new RenderField("block.paragraph", 1, "Paragraph", "WebPageElement", [P("text", PropertyKind.RichText, "text")]));
        catalog.Add(new RenderField("block.image", 1, "Image", "ImageObject",
            [P("image", PropertyKind.Asset, "contentUrl"), P("alt", PropertyKind.Text, "description"), P("caption", PropertyKind.Text, "caption")]));
        catalog.Add(new RenderField("block.video", 1, "Video", "VideoObject",
            [P("video", PropertyKind.Asset, "contentUrl"), P("title", PropertyKind.Text, "name"), P("description", PropertyKind.Text, "description"),
             P("thumbnail", PropertyKind.Asset, "thumbnailUrl"), P("uploadDate", PropertyKind.DateTime, "uploadDate")]));
        catalog.Add(new RenderField("block.gallery", 1, "Gallery", "ImageGallery", [P("title", PropertyKind.Text, "name")],
            [new RenderChildRule("block.image", 1)]));
        catalog.Add(new RenderField("block.section", 1, "Section", "WebPageElement", [P("heading", PropertyKind.Text, "headline")],
            [.. Blocks.Select(b => new RenderChildRule(b, 1))]));
        return catalog;
    }

    public static RenderImage Image(string id, int width, int height, string? alt = null) =>
        new(id, width, height, $"/api/storage/public/acme/{id}", id, "v1", ["webp", "jpg"],
            [new ImageCrop("original", Math.Round(width / (double)height, 4), [new ImageSize(width, height)])], Alt: alt);

    /// <summary>The images Storage knows: a large lead image, a small one, a body image.</summary>
    public static Dictionary<string, RenderImage> Images() => new(StringComparer.Ordinal)
    {
        ["img-lead"] = Image("img-lead", 1600, 900),
        ["img-small"] = Image("img-small", 640, 360),
        ["img-mid"] = Image("img-mid", 1000, 560),
        ["img-body"] = Image("img-body", 1200, 800),
        ["img-og"] = Image("img-og", 1200, 630)
    };

    public static JsonElement J(object value) => JsonSerializer.SerializeToElement(value, RenderJson.Options);

    // ---- Words ----

    private static readonly string[] English = ["the", "metro", "line", "opens", "today", "across", "cairo", "with", "new", "stations"];
    private static readonly string[] Arabic = ["افتتح", "الخط", "الرابع", "لمترو", "القاهرة", "اليوم", "وبالمحطات", "الجديدة", "في", "المدينة"];

    /// <summary><paramref name="count"/> words of running text.</summary>
    public static string Words(int count, string culture = "en") =>
        string.Join(' ', Enumerable.Range(0, count).Select(i => (culture == "ar" ? Arabic : English)[i % 10]));

    // ---- Blocks ----

    public static SourceNode Paragraph(string id, string text) =>
        new(id, "block.paragraph", 1, J(new { text = $"<p>{text}</p>" }), default, null);

    public static SourceNode Heading(string id, string text) => new(id, "block.heading", 1, J(new { text }), default, null);

    public static SourceNode ImageBlock(string id, string image, string? alt, string? caption = null) =>
        new(id, "block.image", 1, J(new Dictionary<string, string?> { ["image"] = image, ["alt"] = alt, ["caption"] = caption }
            .Where(e => e.Value is not null).ToDictionary()), default, null);

    public static SourceNode VideoBlock(string id, string thumbnail) =>
        new(id, "block.video", 1, J(new
        {
            video = "vid-1",
            title = "Inside the new stations",
            description = "A walk through the first stations of the line.",
            thumbnail,
            uploadDate = "2026-11-30T08:00:00+02:00"
        }), default, null);

    public static SourceNode Gallery(string id, params SourceNode[] images) =>
        new(id, "block.gallery", 1, J(new { title = "The line in pictures" }), default, images);

    public static SourceNode Section(string id, string heading, params SourceNode[] children) =>
        new(id, "block.section", 1, J(new { heading }), default, children);

    // ---- Posts ----

    /// <summary>
    /// A news post that passes every built-in rule of the starter policy: a headline and description that fit, a large
    /// lead image with alternative text, 200 words in two sections' worth of paragraphs, a slug.
    /// </summary>
    public static Dictionary<string, object?> GoodValues(string culture = "en") => culture == "ar"
        ? new()
        {
            ["headline"] = "افتتاح الخط الرابع لمترو القاهرة",
            ["description"] = "يربط الخط الجديد الجيزة بالقاهرة الجديدة ويخدم مليون راكب يوميا، كما قال وزير النقل يوم الأحد.",
            ["image"] = "img-lead",
            ["imageAlt"] = "قطار على رصيف محطة الخط الرابع",
            ["author"] = "سارة عادل",
            ["datePublished"] = "2026-11-30T08:00:00+02:00",
            ["inLanguage"] = "ar"
        }
        : new()
        {
            ["headline"] = "Cairo opens metro Line 4",
            ["description"] = "The new line links Giza to New Cairo and will carry a million riders a day, the transport minister said on Sunday.",
            ["image"] = "img-lead",
            ["imageAlt"] = "A train at a Line 4 platform",
            ["author"] = "Sara Adel",
            ["datePublished"] = "2026-11-30T08:00:00+02:00",
            ["inLanguage"] = "en"
        };

    public static SourceNode[] GoodBody(string culture = "en") =>
    [
        Paragraph("p1", Words(100, culture)),
        Heading("h1", culture == "ar" ? "المحطات" : "The stations"),
        Paragraph("p2", Words(100, culture)),
        ImageBlock("i1", "img-body", culture == "ar" ? "رصيف محطة جديدة" : "A new platform", culture == "ar" ? "محطة الجيزة" : "Giza station")
    ];

    public static SourcePost Post(IDictionary<string, object?> values, IEnumerable<SourceNode>? blocks = null, string kind = "post.news",
        IReadOnlyList<SourceTranslation>? translations = null, IReadOnlyDictionary<string, string>? slugs = null, int version = 3, int id = 42) =>
        new(id, kind, version, null, new SourceDocument(kind, 1, J(values.Where(v => v.Value is not null).ToDictionary()), default, [.. blocks ?? []]),
            translations, slugs ?? new Dictionary<string, string> { [values.TryGetValue("inLanguage", out var l) ? (string)l! : "en"] = "cairo-opens-metro-line-4" });

    public static SourcePost Good(string culture = "en") => Post(GoodValues(culture), GoodBody(culture));

    /// <summary>A post's values with some changed (null removes one).</summary>
    public static Dictionary<string, object?> With(this Dictionary<string, object?> values, params (string Key, object? Value)[] changes)
    {
        var copy = new Dictionary<string, object?>(values);
        foreach (var (key, value) in changes) copy[key] = value;
        return copy;
    }

    public static SourceTranslation Translation(string language, Dictionary<string, object> root, Dictionary<string, Dictionary<string, object>>? nodes = null)
    {
        var all = new Dictionary<string, IReadOnlyDictionary<string, SourceTranslatedValue>>
        {
            [PostLanguage.RootId] = root.ToDictionary(e => e.Key, e => new SourceTranslatedValue(J(e.Value)))
        };
        foreach (var (node, values) in nodes ?? []) all[node] = values.ToDictionary(e => e.Key, e => new SourceTranslatedValue(J(e.Value)));
        return new SourceTranslation(language, all);
    }
}

/// <summary>Content, DynamicFields and Storage for a checker, in memory.</summary>
public sealed class TestSources : IPostSource, IRenderCatalogSource, IImageSource, IConceptSource, IRichResultSource, ISeoDefaultsSource
{
    /// <summary>DynamicFields' rich-result answer (null: it does not answer); by default nothing is missing.</summary>
    public RichResultCheck? RichResult { get; set; } = new("Article", []);
    public int RichResultReads { get; private set; }

    /// <summary>The post DynamicFields was last asked about for its rich result.</summary>
    public RenderContent? RichResultPost { get; private set; }

    /// <summary>
    /// DynamicFields' head values resolved with the kind's defaults (W9 P2): null (the default) asks nothing, as a
    /// DynamicFields without the route; a function answers with what it returns (null: no answer).
    /// </summary>
    public Func<RenderContent, string, string?, ResolvedSeoCheck?>? SeoDefaults { get; set; }

    public List<(string Culture, string? SiteName)> SeoDefaultsAsked { get; } = [];

    Task<ResolvedSeoCheck?> ISeoDefaultsSource.ResolveAsync(RenderContent post, string culture, string? siteName, CancellationToken ct)
    {
        SeoDefaultsAsked.Add((culture, siteName));
        return Task.FromResult(SeoDefaults?.Invoke(post, culture, siteName));
    }

    Task<RichResultCheck?> IRichResultSource.CheckAsync(RenderContent post, CancellationToken ct)
    {
        RichResultReads++;
        RichResultPost = post;
        return Task.FromResult(RichResult);
    }

    /// <summary>Keywords' concepts by id (the check's keyword links); <see cref="KeywordsDown"/>: Keywords does not answer.</summary>
    public Dictionary<string, PostConcept> Concepts { get; set; } = new(StringComparer.Ordinal);
    public bool KeywordsDown { get; set; }
    public int ConceptReads { get; private set; }

    public Task<IReadOnlyList<PostConcept>?> ConceptsAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        ConceptReads++;
        return Task.FromResult<IReadOnlyList<PostConcept>?>(KeywordsDown ? null : [.. ids.Where(Concepts.ContainsKey).Select(id => Concepts[id])]);
    }

    /// <summary>The related posts seo.related lists (the module's index, in the module).</summary>
    public List<RelatedPost> Related { get; set; } = [];

    public SourcePost? Post { get; set; }
    public PostReadStatus Status { get; set; } = PostReadStatus.Found;
    public RenderCatalog Catalog { get; set; } = TestPosts.Catalog();
    public Dictionary<string, RenderImage> Images { get; set; } = TestPosts.Images();
    public bool DynamicFieldsDown { get; set; }

    /// <summary>DynamicFields answers 403 to a display draft ask (the caller lacks <c>dynamicfields.displays</c>).</summary>
    public bool DraftsForbidden { get; set; }
    public int PostReads { get; private set; }
    public int CatalogReads { get; private set; }

    public Task<(PostReadStatus Status, SourcePost? Post)> GetAsync(string postId, CancellationToken ct)
    {
        PostReads++;
        return Task.FromResult(Status == PostReadStatus.Found && Post is not null && postId == Post.Id.ToString()
            ? (PostReadStatus.Found, (SourcePost?)Post)
            : (Status == PostReadStatus.Found ? PostReadStatus.NotFound : Status, null));
    }

    public Task<RenderField?> FieldAsync(string key, int version, CancellationToken ct = default)
    {
        CatalogReads++;
        if (DynamicFieldsDown) throw new HttpRequestException("DynamicFields is down");
        return Task.FromResult(Catalog.Field(key, version));
    }

    /// <summary>Every display asked of DynamicFields (the studio's check asks for drafts).</summary>
    public List<DisplayRequest> Resolved { get; } = [];

    public Task<IReadOnlyList<DisplayResolution>> ResolveAsync(IReadOnlyList<DisplayRequest> requests, CancellationToken ct = default)
    {
        Resolved.AddRange(requests);
        if (DraftsForbidden && requests.Any(r => r.Draft))
            throw new HttpRequestException("DynamicFields answered 403 (Forbidden) when asked for a display.", null, System.Net.HttpStatusCode.Forbidden);
        return Task.FromResult<IReadOnlyList<DisplayResolution>>([.. requests.Select(r => new DisplayResolution(r.Field, r.Version, r.Display, true, []))]);
    }

    public Task<IReadOnlyDictionary<string, RenderImage>> ImagesAsync(IReadOnlyCollection<string> fileIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, RenderImage>>(fileIds.Where(Images.ContainsKey).ToDictionary(id => id, id => Images[id]));

    public string? AssetOrigin => "https://api.example.test";

    /// <summary>A checker over these sources, the given policy (none stored: the starter policy) and tenant.</summary>
    public PostChecker Checker(PolicyDocument? policy = null, string tenant = "acme", IMemoryCache? cache = null, int cacheMinutes = 5,
        IReadRepository<SeoPolicy>? policies = null, IEnumerable<IPageRule>? rules = null, IRenderCatalogSource? catalogs = null,
        IConceptDirectory? directory = null, ISuggestionStore? suggestions = null)
    {
        IRuleCatalog catalog = new BuiltInRuleCatalog();
        if (policies is null)
        {
            policies = Substitute.For<IReadRepository<SeoPolicy>>();
            var stored = policy is null ? null : SeoPolicy.Create(policy, catalog.Find, "editor", TestClockTime.Now, null);
            policies.FirstOrDefaultAsync(Arg.Any<ISpecification<SeoPolicy>>(), Arg.Any<CancellationToken>()).Returns(stored);
        }
        var tenants = Substitute.For<ITenantContext>();
        tenants.Tenant.Returns(new TenantInfo(tenant, tenant, TenantStatus.Active, [], "", ""));
        tenants.TenantId.Returns(tenant);
        // As in the module: the keyword-link hook and seo.related's source, in the render's services.
        var services = new ServiceCollection().AddLogging().AddSeoRendering()
            .AddSingleton<IRelatedPostSource>(new ListedRelatedPosts(this)).BuildServiceProvider();
        return new PostChecker(this, catalogs ?? this, this, this, new DisplayPageRenderer(services, NullLoggerFactory.Instance),
            services.GetRequiredService<SeoRenderScope>(), new PolicyReader(policies, catalog), catalog, rules ?? BuiltInPageRules.All, cache ?? new MemoryCache(new MemoryCacheOptions()), tenants,
            Options.Create(new SeoOptions { CheckCacheMinutes = cacheMinutes }), new FixedTime(), NullLogger<PostChecker>.Instance,
            directory, suggestions, this, SeoDefaults is null ? null : this);
    }

    private sealed class ListedRelatedPosts(TestSources sources) : IRelatedPostSource
    {
        public Task<IReadOnlyList<RelatedPost>> RelatedAsync(RelatedPostsQuery query, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RelatedPost>>([.. sources.Related.Take(query.Limit)]);
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => TestClockTime.Now;
    }
}

public static class TestClockTime
{
    public static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
}

/// <summary>Keywords' concept list for the text match, in memory; <see cref="Down"/>: Keywords does not answer.</summary>
public sealed class TestDirectory : IConceptDirectory
{
    public List<DirectoryConcept> Concepts { get; } = [];
    public bool Down { get; set; }
    public int Reads { get; private set; }

    public TestDirectory Add(string id, string name, string? type = null, params string[] labels)
    {
        Concepts.Add(new DirectoryConcept(id, name, type, [name, .. labels]));
        return this;
    }

    public Task<IReadOnlyList<DirectoryConcept>?> ConceptsAsync(CancellationToken ct)
    {
        Reads++;
        return Task.FromResult<IReadOnlyList<DirectoryConcept>?>(Down ? null : [.. Concepts]);
    }

    /// <summary>The concepts the tests name: Cairo (a city), the metro, Giza, New Cairo, in English and Arabic.</summary>
    public static TestDirectory Cairo() => new TestDirectory()
        .Add("102", "Cairo", "City", "القاهرة")
        .Add("101", "Metro", "Thing", "metro line", "مترو")
        .Add("103", "Giza", "City", "الجيزة")
        .Add("104", "New Cairo", "City", "القاهرة الجديدة");
}

/// <summary>The stored suggestions and dismissals, in memory.</summary>
public sealed class TestSuggestionStore : ISuggestionStore
{
    public List<StoredSuggestions> Stored { get; } = [];
    public List<DismissedSuggestion> Dismissed { get; } = [];
    public int Saves { get; private set; }

    public Task<StoredSuggestions?> StoredAsync(int postId, string culture, string language, CancellationToken ct) =>
        Task.FromResult(Stored.FirstOrDefault(s => s.PostId == postId && s.Culture == culture.ToLowerInvariant() && s.Language == language));

    public void Add(StoredSuggestions stored) => Stored.Add(stored);

    public Task<IReadOnlyList<DismissedSuggestion>> DismissedAsync(int postId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DismissedSuggestion>>([.. Dismissed.Where(d => d.PostId == postId)]);

    public void Add(DismissedSuggestion dismissed) => Dismissed.Add(dismissed);

    public void Remove(DismissedSuggestion dismissed) => Dismissed.Remove(dismissed);

    public Task SaveAsync(CancellationToken ct)
    {
        Saves++;
        return Task.CompletedTask;
    }
}
