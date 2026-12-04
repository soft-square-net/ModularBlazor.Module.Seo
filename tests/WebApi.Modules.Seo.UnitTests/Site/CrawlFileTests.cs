using System.Text.Json;
using soft.square.net.WebApi.Modules.Seo.Core.Site;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Site;

/// <summary>robots.txt by crawler group, and tdmrep.json following the training choice; both follow the indexable flag.</summary>
public class CrawlFileTests
{
    private static readonly string[] Training = [.. CrawlerCatalog.All.Where(c => c.Group == CrawlerGroups.AiTraining).Select(c => c.UserAgent)];

    [Fact]
    public void The_starter_robots_allows_everyone_but_AI_training()
    {
        var robots = RobotsTxt.Build(SiteSettings.Starter, indexable: true);

        robots.ShouldStartWith("User-agent: *\nAllow: /\n\n# AI training: blocked\n");
        foreach (var token in Training) robots.ShouldContain($"User-agent: {token}\n");
        robots.ShouldEndWith("Disallow: /\n");
        robots.ShouldNotContain("Googlebot");
        robots.ShouldNotContain("OAI-SearchBot");
        robots.Split('\n').Count(l => l == "Disallow: /").ShouldBe(1);
    }

    [Fact]
    public void Overrides_paths_own_crawlers_sitemaps_and_extra_lines_are_written()
    {
        var site = new SiteSettings(
            Groups: new Dictionary<string, bool> { [CrawlerGroups.AiAnswers] = false },
            Crawlers: new Dictionary<string, bool> { ["GPTBot"] = true, ["Googlebot"] = false, ["ZetaBot"] = false, ["AlphaBot"] = false, ["FriendBot"] = true },
            Disallow: ["/search", "/drafts/"],
            RobotsLines: ["# Contact: seo@example.com"]);

        var robots = RobotsTxt.Build(site, true, ["https://www.example.com/sitemap.xml"]);

        robots.ShouldStartWith("User-agent: *\nDisallow: /search\nDisallow: /drafts/\n");
        robots.ShouldContain("# Search: blocked\nUser-agent: Googlebot\nDisallow: /\n");
        robots.ShouldContain("# AI answers: blocked\nUser-agent: OAI-SearchBot\n");
        robots.ShouldContain("# Other crawlers: blocked\nUser-agent: AlphaBot\nUser-agent: ZetaBot\nDisallow: /\n");
        robots.ShouldNotContain("User-agent: GPTBot");
        robots.ShouldNotContain("FriendBot");
        robots.ShouldContain("\nSitemap: https://www.example.com/sitemap.xml\n");
        robots.ShouldEndWith("\n# Contact: seo@example.com\n");
    }

    [Fact]
    public void An_environment_that_is_not_indexed_keeps_every_crawler_out()
    {
        var site = new SiteSettings(Groups: new Dictionary<string, bool> { [CrawlerGroups.AiTraining] = true }, RobotsLines: ["Allow: /"]);

        RobotsTxt.Build(site, indexable: false, ["https://x/sitemap.xml"])
            .ShouldBe("# This environment is not indexed.\nUser-agent: *\nDisallow: /\n");
    }

    [Theory]
    [InlineData(false, true, 1)]  // training blocked: rights reserved
    [InlineData(true, true, 0)]   // training allowed
    [InlineData(true, false, 1)]  // not indexed: reserved whatever the choice
    public void Tdmrep_follows_the_training_choice(bool training, bool indexable, int reserved)
    {
        var site = new SiteSettings(Groups: new Dictionary<string, bool> { [CrawlerGroups.AiTraining] = training });

        var json = TdmRep.Build(site, indexable);

        json.ShouldBe($$"""[{"location":"/","tdm-reservation":{{reserved}}}]""");
        using var document = JsonDocument.Parse(json);
        document.RootElement[0].GetProperty("tdm-reservation").GetInt32().ShouldBe(reserved);
    }
}
