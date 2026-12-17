using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.ModularBlazor.Abstractions.Users;
using soft.square.net.Module.Seo.Panel;

namespace soft.square.net.Module.Seo.Tests;

/// <summary>
/// The SEO panel rendered for real (Blazor's HTML renderer, no browser) against fake answers from Content, the policy and
/// the check: what it reads, checks and shows when it opens. Set SEO_PANEL_HTML to a folder to keep the HTML it rendered.
/// </summary>
public class PanelRenderTests
{
    private const string Post = """
        {
          "id": 42, "postKind": "post.news", "title": "Floods", "body": "", "version": 3,
          "document": { "schemaId": "post.news", "schemaVersion": 2, "style": {}, "children": [],
            "content": { "headline": "Floods close the coast road as the storm moves north overnight and schools stay shut", "inLanguage": "en",
                         "description": "The coast road is closed between the two bridges while crews clear the water; schools in the district stay shut on Monday.",
                         "image": "lead-1" } },
          "translations": [ { "language": "ar", "nodes": { "$root": {
              "headline": { "value": "الفيضانات تغلق الطريق الساحلي مع تحرك العاصفة شمالاً خلال الليل وإغلاق المدارس", "sourceHash": "x" },
              "description": { "value": "أُغلق الطريق الساحلي بين الجسرين ريثما تزيل الفرق المياه، وتبقى مدارس المنطقة مغلقة يوم الاثنين.", "sourceHash": "y" } } } } ],
          "slugs": { "en": "floods-close-coast-road", "ar": "الفيضانات-تغلق-الطريق" }, "urlPrefix": "news",
          "actions": { "editValues": true, "translate": true }
        }
        """;

    private const string Policy = """
        { "version": 4, "postKind": "post.news", "language": "en",
          "rules": [ { "rule": "title-width", "level": "warning", "limits": { "maxPixels": 580 }, "available": true, "fromPolicy": true } ],
          "profile": { "name": "The Daily Coast", "primaryHost": "www.dailycoast.example" } }
        """;

    private static string Check(string culture) => $$"""
        { "policyVersion": 4, "post": { "id": "42", "version": 3, "culture": "{{culture}}", "kind": "post.news" }, "passed": false,
          "findings": [
            { "rule": "title-width", "level": "warning", "message": "The title is 812 px wide; aim for 580 px or less.", "fix": "Shorten the SEO title.",
              "where": { "property": "headline", "culture": "{{culture}}" }, "measure": { "value": 812, "limit": 580, "unit": "pixels" } },
            { "rule": "lead-image-alt", "level": "blocks", "message": "The lead image has no alternative text.", "fix": "Describe what the image shows.",
              "where": { "property": "imageAlt", "culture": "{{culture}}" } },
            { "rule": "og-set", "level": "warning", "message": "The Open Graph card has no image of 1200 px or wider.",
              "where": { "property": "ogImage", "culture": "{{culture}}" } },
            { "rule": "image-alt", "level": "blocks", "message": "An image in the body has no alternative text.",
              "where": { "content": "node-7", "property": "image", "culture": "{{culture}}" } }
          ],
          "notChecked": ["internal-link"], "notes": [], "checkedAt": "2026-12-02T09:00:00Z" }
        """;

    [Fact]
    public async Task On_opening_it_reads_the_post_checks_it_and_lists_the_results_with_their_previews()
    {
        var (html, calls) = await RenderAsync(culture: null, arabic: false, goTo: true);

        calls.ShouldContain("GET api/content/posts/42");
        calls.ShouldContain(c => c.StartsWith("GET api/seo/policy/resolve?postKind=post.news&language=en"));
        calls.ShouldContain("POST api/seo/check {\"postId\":\"42\",\"version\":3,\"culture\":\"en\",\"displays\":null}");

        html.ShouldContain("Validate");
        html.ShouldContain("Blocks publishing: 2");
        // Blocks first: both blocking results come before the first warning.
        html.IndexOf("An image in the body", StringComparison.Ordinal).ShouldBeLessThan(html.IndexOf("812 px", StringComparison.Ordinal));
        html.IndexOf("The lead image has no", StringComparison.Ordinal).ShouldBeLessThan(html.IndexOf("812 px", StringComparison.Ordinal));
        html.ShouldContain("Go to Headline");
        html.ShouldContain("Go to the block");
        html.ShouldContain("Go to Open Graph image");
        html.ShouldContain("812 / 580 pixels");
        // The search result: the publication, its address, the headline cut to 580 px.
        html.ShouldContain("The Daily Coast");
        html.ShouldContain("www.dailycoast.example › news › floods-close-coast-road");
        var title = SearchPreview.Title("Floods close the coast road as the storm moves north overnight and schools stay shut", 580);
        title.Truncated.ShouldBeTrue();
        html.ShouldContain($"<div class=\"seo-serp-title\">{title.Shown}</div>");
        html.ShouldContain("Save SEO values");
        await KeepAsync("panel-en.html", html);
    }

    [Theory]
    [InlineData("\"siteHost\": \"news.acme.localhost\"", "news.acme.localhost › news › floods-close-coast-road")]
    [InlineData("\"siteHost\": null", "(site address) › news › floods-close-coast-road")]
    public async Task The_address_line_is_the_sites_host_the_server_resolved(string siteHost, string line)
    {
        // The profile in the post's language has no primary host: the server names the site's host from another
        // language's profile or the tenant's host names, or none.
        var policy = $$"""
            { "version": 4, "postKind": "post.news", "language": "en", "rules": [],
              "profile": { "name": "The Daily Coast" },
              "linking": { "enabled": true, "maxLinks": 10, "rel": "nofollow", "tagPrefix": null },
              {{siteHost}} }
            """;
        var (html, _) = await RenderAsync(culture: null, arabic: false, goTo: false, policy);

        html.ShouldContain(line);
        html.ShouldNotContain("example.com");
    }

    [Fact]
    public async Task The_search_result_shows_the_address_content_plans_for_the_post_such_as_a_dated_one()
    {
        // A dated news kind: the address has the first publish day and the public id, not the slug.
        var dated = Post.Replace("\"urlPrefix\": \"news\",",
            "\"urlPrefix\": \"news\", \"urlPattern\": \"{urlPrefix}/{year}/{month}/{day}/{publicId}\", " +
            "\"plannedPaths\": { \"und\": \"/news/2026/12/02/k3x9q2m7ab\" },", StringComparison.Ordinal);

        var (html, _) = await RenderAsync(culture: null, arabic: false, goTo: true, post: dated);

        html.ShouldContain("www.dailycoast.example › news › 2026 › 12 › 02 › k3x9q2m7ab");
        html.ShouldNotContain("floods-close-coast-road</");
    }

    [Fact]
    public async Task Without_a_go_to_handler_only_results_about_the_panel_s_values_have_the_link()
    {
        var (html, _) = await RenderAsync(culture: null, arabic: false, goTo: false);

        html.ShouldContain("Go to Open Graph image");
        html.ShouldNotContain("Go to Headline");
        html.ShouldNotContain("Go to the block");
    }

    [Fact]
    public async Task In_arabic_the_values_and_previews_run_right_to_left_and_check_the_translation()
    {
        var (html, calls) = await RenderAsync(culture: "ar", arabic: true, goTo: true);

        calls.ShouldContain("POST api/seo/check {\"postId\":\"42\",\"version\":3,\"culture\":\"ar\",\"displays\":null}");
        html.ShouldContain("dir=\"rtl\" lang=\"ar\"");
        html.ShouldContain("افحص"); // Validate
        html.ShouldContain("نتيجة البحث"); // Search result
        html.ShouldContain(SearchPreview.Ellipsis);
        html.ShouldContain("الصور واحدة في كل اللغات"); // shared values are changed in the original language
        await KeepAsync("panel-ar.html", html);
    }

    // ---- The rendering ----

    [Fact]
    public async Task In_the_studio_it_checks_with_the_display_drafts()
    {
        var (_, calls) = await RenderAsync(culture: null, arabic: false, goTo: true, displays: "draft");
        calls.ShouldContain("POST api/seo/check {\"postId\":\"42\",\"version\":3,\"culture\":\"en\",\"displays\":\"draft\"}");
    }

    internal static async Task<(string Html, List<string> Calls)> RenderAsync(string? culture, bool arabic, bool goTo, string? policy = null,
        string? post = null, string? displays = null, Dictionary<string, string>? extra = null)
    {
        var calls = new List<string>();
        var handler = new FakeApi(calls, culture ?? "en", policy ?? Policy, post ?? Post, extra);
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://gateway.test/") });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(http);
        services.AddSingleton<IStringLocalizerFactory>(new JsonTexts(arabic));
        services.AddSingleton(new MudTailRuntime(Substitute.For<IJSRuntime>()));
        services.AddSingleton<NavigationManager>(new TestNavigation());
        services.AddSingleton(Substitute.For<IUserPermissions>());
        services.AddSingleton(Substitute.For<IModuleDialogs>());
        services.AddSingleton(Substitute.For<IUserNameService>());
        services.AddSingleton(Substitute.For<AuthenticationStateProvider>());
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        var previous = CultureInfo.CurrentUICulture;
        var parameters = new Dictionary<string, object?> { ["PostId"] = "42", ["Culture"] = culture, ["Displays"] = displays };
        if (goTo) parameters["GoTo"] = EventCallback.Factory.Create<string>(new object(), (string _) => { });
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<SeoPanel>(ParameterView.FromDictionary(parameters));
            return output.ToHtmlString();
        });
        return (WebUtility.HtmlDecode(html), calls);
    }

    /// <summary>Keeps the HTML with the module's stylesheet, to look at in a browser.</summary>
    private static async Task KeepAsync(string name, string html)
    {
        if (Environment.GetEnvironmentVariable("SEO_PANEL_HTML") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var css = await File.ReadAllTextAsync(Path.Combine(TextsAndStylesTests.RepoRoot(), "src", "Module.Seo", "wwwroot", "seo.css"));
        var dir = name.Contains("-ar") ? "rtl" : "ltr";
        await File.WriteAllTextAsync(Path.Combine(folder, name),
            $"<!doctype html><html dir=\"{dir}\"><head><meta charset=\"utf-8\"><style>{css}</style><link rel=\"stylesheet\" href=\"mudtail.css\"></head>" +
            $"<body style=\"max-width:380px;margin:16px auto;font-family:system-ui\">{html}</body></html>");
    }

    private const string Suggestions = """
        { "postId": "42", "version": 3, "culture": "en", "computedAt": "2026-12-02T09:00:00Z",
          "suggestions": [ { "key": "7", "conceptId": "7", "name": "Coast road", "fits": "mentions", "value": "keywords", "score": 0.6,
                             "reasons": ["In the headline"], "sources": ["seo.text"] } ],
          "values": [ { "key": "keywords", "fits": "keywords", "multiple": true } ], "dismissed": [],
          "sources": [ { "module": "seo", "key": "seo.text", "answered": true, "count": 1 } ] }
        """;

    [Theory]
    [InlineData(false, "Suggest with AI")]
    [InlineData(true, "اقترح بالذكاء الاصطناعي")]
    public async Task Suggest_with_AI_shows_when_the_AI_can_serve_the_caller(bool arabic, string button)
    {
        var (html, calls) = await RenderAsync(culture: null, arabic: arabic, goTo: false,
            extra: new() { ["api/seo/suggestions/42?culture=en"] = Suggestions, ["api/ai/keywords/availability"] = """{ "available": true }""" });

        calls.ShouldContain("GET api/ai/keywords/availability");
        html.ShouldContain("Coast road");
        html.ShouldContain(button);
    }

    [Theory]
    [InlineData("""{ "available": false, "reason": "off" }""")]
    [InlineData(null)] // Module.Ai not installed: the gateway answers 404
    public async Task Without_the_AI_there_is_no_Suggest_with_AI(string? availability)
    {
        var extra = new Dictionary<string, string> { ["api/seo/suggestions/42?culture=en"] = Suggestions };
        if (availability is not null) extra["api/ai/keywords/availability"] = availability;

        var (html, _) = await RenderAsync(culture: null, arabic: false, goTo: false, extra: extra);

        html.ShouldContain("Coast road");
        html.ShouldNotContain("Suggest with AI");
    }

    private sealed class FakeApi(List<string> calls, string culture, string policy, string post, Dictionary<string, string>? extra = null) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery.TrimStart('/');
            var body = request.Content is null ? "" : " " + await request.Content.ReadAsStringAsync(ct);
            calls.Add($"{request.Method} {path}{body}");
            string? json = path switch
            {
                "api/content/posts/42" => post,
                _ when path.StartsWith("api/seo/policy/resolve", StringComparison.Ordinal) => policy,
                "api/seo/check" => Check(culture),
                _ when extra is not null && extra.TryGetValue(path, out var answer) => answer,
                _ => null
            };
            return json is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("http://client.test/", "http://client.test/contents/posts/42");
    }

    /// <summary>The module's texts: the English keys themselves, or i18n/ar.json.</summary>
    private sealed class JsonTexts(bool arabic) : IStringLocalizerFactory, IStringLocalizer
    {
        private readonly Dictionary<string, string> _arabic = arabic
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(
                Path.Combine(TextsAndStylesTests.RepoRoot(), "src", "Module.Seo", "i18n", "ar.json")))!
            : [];

        public IStringLocalizer Create(Type resourceSource) => this;
        public IStringLocalizer Create(string baseName, string location) => this;

        public LocalizedString this[string name] => new(name, _arabic.GetValueOrDefault(name, name));

        public LocalizedString this[string name, params object[] arguments] =>
            new(name, string.Format(CultureInfo.InvariantCulture, _arabic.GetValueOrDefault(name, name), arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
