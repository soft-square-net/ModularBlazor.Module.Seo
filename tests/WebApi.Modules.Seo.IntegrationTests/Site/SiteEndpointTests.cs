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
        (await http.GetAsync("/api/seo/site/sitemap.xml", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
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
}
