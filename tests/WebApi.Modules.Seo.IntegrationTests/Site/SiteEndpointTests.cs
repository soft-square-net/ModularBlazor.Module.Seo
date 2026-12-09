using System.Net;
using System.Net.Http.Json;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.IntegrationTests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Site;

/// <summary>The public answers over HTTP, anonymous (no Authorization), the tenant from X-Tenant: their routes, types and caching.</summary>
public sealed class SiteEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Robots_is_plain_text_kept_an_hour()
    {
        await using var host = await CheckHost.StartAsync();

        using var response = await host.Client(authorization: null).GetAsync("/api/seo/site/robots.txt", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/plain");
        response.Headers.CacheControl!.MaxAge.ShouldBe(TimeSpan.FromHours(1));
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("User-agent: GPTBot\n");
    }

    [Fact]
    public async Task Tdmrep_is_served_under_well_known_and_other_paths_are_404()
    {
        await using var host = await CheckHost.StartAsync();
        var http = host.Client(authorization: null);

        (await http.GetStringAsync("/api/seo/site/.well-known/tdmrep.json", Ct)).ShouldBe("""[{"location":"/","tdm-reservation":1}]""");
        (await http.GetAsync("/api/seo/site/nothing.xml", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_JSON_answers_win_over_the_files_route()
    {
        await using var host = await CheckHost.StartAsync();
        await host.StoreAsync(StarterPolicy.Create() with
        {
            Profiles = new Dictionary<string, PublicationProfile> { ["en"] = new(Name: "Daily", Description: "News") },
            Publication = new PublicationSettings(true, "www.daily.com")
        });
        var http = host.Client(authorization: null);

        var settings = await http.GetFromJsonAsync<SiteSettingsDto>("/api/seo/site/settings.json", Ct);
        settings!.Amp.ShouldBeTrue();
        settings.PrimaryHost.ShouldBe("www.daily.com");

        (await http.GetFromJsonAsync<SiteRedirectsDto>("/api/seo/site/redirects.json", Ct))!.Items.ShouldBeEmpty();

        var head = await http.GetFromJsonAsync<SiteHeadDto>("/api/seo/site/head.json?page=home&language=en", Ct);
        head.ShouldBe(new SiteHeadDto("home", "en", 1, "Daily", "News", false, null));
        (await http.GetAsync("/api/seo/site/head.json?page=nope&language=en", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_profile_answers_the_publishers_name_logo_and_profiles_in_the_language_read_anonymously()
    {
        await using var host = await CheckHost.StartAsync();
        await host.StoreAsync(StarterPolicy.Create() with
        {
            Profiles = new Dictionary<string, PublicationProfile>
            {
                ["en"] = new(Name: "Daily", Logo: new ProfileImage(null, "https://cdn.daily.com/logo.png", 512, 512),
                    SameAs: ["https://www.wikidata.org/wiki/Q1"]),
                ["ar"] = new(Name: "اليومية")
            }
        });
        var http = host.Client(authorization: null);

        var en = await http.GetFromJsonAsync<SiteProfileDto>("/api/seo/site/profile.json?language=en", Ct);
        en!.Name.ShouldBe("Daily");
        en.Logo.ShouldBe(new SiteProfileImage("https://cdn.daily.com/logo.png", 512, 512));
        en.SameAs.ShouldBe(["https://www.wikidata.org/wiki/Q1"]);

        var ar = await http.GetFromJsonAsync<SiteProfileDto>("/api/seo/site/profile.json?language=ar", Ct);
        ar!.Name.ShouldBe("اليومية");
        ar.Logo.ShouldBeNull();

        // A language with no profile is an answer with nothing set; a bad language is a 400.
        (await http.GetFromJsonAsync<SiteProfileDto>("/api/seo/site/profile.json?language=fr", Ct))!.Name.ShouldBeNull();
        (await http.GetAsync("/api/seo/site/profile.json?language=%3Cx%3E", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    /// <summary>A page of Content's list as Content writes it (wave 9a's <c>PublicList</c>), with what Module.Seo does not read.</summary>
    private static string List(string language, string path, string? term = null)
    {
        var subject = term is null ? "null" : "{\"id\":\"12\",\"name\":\"" + term + "\",\"slug\":\"sports\",\"description\":\"Games\",\"nameLanguage\":\"en\",\"slugInLanguage\":false}";
        var first = DateTimeOffset.UtcNow.AddHours(-1).ToString("O");
        var updated = DateTimeOffset.UtcNow.ToString("O");
        return $$"""
            {"language":"{{language}}","page":1,"pageSize":100,"total":1,"display":null,"term":{{subject}},"concept":null,
             "items":[{"publicId":"abc","postKind":"post.news","title":"Metro opens","summary":"The first line.",
               "leadImage":{"fileId":"f1","url":"https://cdn.daily.com/f1.webp","width":1600,"height":900,"alt":"A station","image":{"fileId":"f1"} },
               "firstPublishedAt":"{{first}}","publishedAt":"{{first}}","updatedAt":"{{updated}}","path":"{{path}}",
               "addresses":[{"culture":"en","path":"/en/news/metro"},{"culture":"ar","path":"/ar/news/metro"}],
               "noIndex":false,"canonical":null,"canonicalElsewhere":false,"html":null}]}
            """;
    }

    private static async Task<CheckHost> SiteAsync()
    {
        var host = await CheckHost.StartAsync();
        await host.StoreAsync(StarterPolicy.Create() with
        {
            Profiles = new Dictionary<string, PublicationProfile> { ["en"] = new(Name: "Daily"), ["ar"] = new(Name: "اليومية") },
            Publication = new PublicationSettings(false, "www.daily.com")
        });
        host.Gateway.Lists["/api/content/public/lists/en"] = List("en", "/en/news/metro");
        host.Gateway.Lists["/api/content/public/lists/ar"] = List("ar", "/ar/news/metro");
        host.Gateway.Lists["/api/content/public/lists/en/terms/sports"] = List("en", "/en/news/metro", "Sports");
        return host;
    }

    [Fact]
    public async Task The_sitemaps_are_XML_read_anonymously_from_Contents_lists_with_the_tenant()
    {
        await using var host = await SiteAsync();
        var http = host.Client(authorization: null);

        using var index = await http.GetAsync("/api/seo/site/sitemap.xml", Ct);
        index.StatusCode.ShouldBe(HttpStatusCode.OK);
        index.Content.Headers.ContentType!.MediaType.ShouldBe("application/xml");
        index.Headers.CacheControl!.MaxAge.ShouldBe(TimeSpan.FromMinutes(5));
        var parts = await index.Content.ReadAsStringAsync(Ct);
        parts.ShouldContain("<loc>https://www.daily.com/sitemap-pages.xml</loc>");
        var month = DateTimeOffset.UtcNow.AddHours(-1).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        parts.ShouldContain($"<loc>https://www.daily.com/sitemap-posts-{month}.xml</loc>");

        var posts = await http.GetStringAsync($"/api/seo/site/sitemap-posts-{month}.xml", Ct);
        posts.ShouldContain("<loc>https://www.daily.com/en/news/metro</loc>");
        posts.ShouldContain("<xhtml:link rel=\"alternate\" hreflang=\"ar\" href=\"https://www.daily.com/ar/news/metro\" />");
        posts.ShouldContain("<image:loc>https://cdn.daily.com/f1.webp</image:loc>");

        using var news = await http.GetAsync("/api/seo/site/sitemap-news.xml", Ct);
        news.Headers.CacheControl!.MaxAge.ShouldBe(TimeSpan.FromMinutes(1));
        (await news.Content.ReadAsStringAsync(Ct)).ShouldContain("<news:name>Daily</news:name>");

        var lists = host.Gateway.Requests.Where(r => r.Path.StartsWith("/api/content/public/lists/", StringComparison.Ordinal)).ToList();
        lists.ShouldNotBeEmpty();
        lists.ShouldAllBe(r => r.Authorization == null && r.Tenant == host.Tenant);
        lists.ShouldContain(r => r.Path == "/api/content/public/lists/en?page=1&pageSize=100");

        (await http.GetStringAsync("/api/seo/site/robots.txt", Ct)).ShouldContain("Sitemap: https://www.daily.com/sitemap-news.xml\n");
    }

    [Fact]
    public async Task Feeds_are_RSS_and_Atom()
    {
        await using var host = await SiteAsync();
        var http = host.Client(authorization: null);

        using var rss = await http.GetAsync("/api/seo/site/en/sports/feed.xml", Ct);
        rss.StatusCode.ShouldBe(HttpStatusCode.OK);
        rss.Content.Headers.ContentType!.MediaType.ShouldBe("application/rss+xml");
        var body = await rss.Content.ReadAsStringAsync(Ct);
        body.ShouldContain("<title>Sports – Daily</title>");
        body.ShouldContain("<media:content url=\"https://cdn.daily.com/f1.webp\" medium=\"image\" type=\"image/webp\" width=\"1600\" height=\"900\">");

        using var atom = await http.GetAsync("/api/seo/site/ar/atom.xml", Ct);
        atom.Content.Headers.ContentType!.MediaType.ShouldBe("application/atom+xml");
        (await atom.Content.ReadAsStringAsync(Ct)).ShouldContain("<title>اليومية</title>");

        (await http.GetAsync("/api/seo/site/en/nothing/feed.xml", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.GetAsync("/api/seo/site/llms.txt", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound); // off by default
    }

    [Fact]
    public async Task When_Contents_lists_do_not_answer_the_sitemap_is_503()
    {
        await using var host = await SiteAsync();
        host.Gateway.ContentDown = true;

        (await host.Client(authorization: null).GetAsync("/api/seo/site/sitemap.xml", Ct)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }
}
