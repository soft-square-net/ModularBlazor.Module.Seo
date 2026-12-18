namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Site;

/// <summary>The site settings and AMP/primary host in the policy: defaults, overrides, validation and storage.</summary>
public class SiteSettingsTests
{
    private static (PolicyDocument Policy, IReadOnlyList<string> Problems) Normalize(PolicyDocument policy) =>
        PolicyValidation.Normalize(policy, RuleCatalog.Find);

    [Fact]
    public void Search_and_AI_answers_are_allowed_and_AI_training_blocked_by_default()
    {
        var site = SiteSettings.Starter;

        site.Allows(CrawlerGroups.Search).ShouldBeTrue();
        site.Allows(CrawlerGroups.AiAnswers).ShouldBeTrue();
        site.Allows(CrawlerGroups.AiTraining).ShouldBeFalse();
        site.AllowsTraining.ShouldBeFalse();
        site.ThinTagThreshold.ShouldBe(3);
        site.LlmsTxt.ShouldBeFalse();
        site.Allows(CrawlerCatalog.Find("GPTBot")!).ShouldBeFalse();
        site.Allows(CrawlerCatalog.Find("OAI-SearchBot")!).ShouldBeTrue();
        site.Allows(CrawlerCatalog.Find("googlebot")!).ShouldBeTrue();
    }

    [Fact]
    public void A_crawler_override_wins_over_its_group()
    {
        var site = new SiteSettings(Groups: new Dictionary<string, bool> { [CrawlerGroups.AiAnswers] = false },
            Crawlers: new Dictionary<string, bool> { ["GPTBot"] = true, ["PerplexityBot"] = true });

        site.Allows(CrawlerCatalog.Find("GPTBot")!).ShouldBeTrue();
        site.Allows(CrawlerCatalog.Find("ClaudeBot")!).ShouldBeFalse();
        site.Allows(CrawlerCatalog.Find("PerplexityBot")!).ShouldBeTrue();
        site.Allows(CrawlerCatalog.Find("ChatGPT-User")!).ShouldBeFalse();
    }

    [Fact]
    public void The_shipped_list_has_every_group_and_no_duplicate()
    {
        CrawlerCatalog.All.Select(c => c.Group).Distinct().ShouldBe(CrawlerGroups.All, ignoreOrder: true);
        CrawlerCatalog.All.Select(c => c.UserAgent.ToLowerInvariant()).ShouldBeUnique();
        CrawlerCatalog.All.ShouldAllBe(c => PolicyText.UserAgentPattern().IsMatch(c.UserAgent));
        new[] { "Googlebot", "Bingbot", "OAI-SearchBot", "ChatGPT-User", "PerplexityBot", "GPTBot", "Google-Extended", "ClaudeBot", "CCBot",
            "Applebot-Extended", "Bytespider" }.ShouldAllBe(t => CrawlerCatalog.Find(t) != null);
    }

    [Fact]
    public void Validation_writes_the_site_settings_the_stored_way()
    {
        var policy = StarterPolicy.Create() with
        {
            Site = new SiteSettings(
                Groups: new Dictionary<string, bool> { [" AI-Training "] = true },
                Crawlers: new Dictionary<string, bool> { ["gptbot"] = true, ["MyBot"] = false },
                Disallow: ["search", " /drafts/ ", "/search", ""],
                RobotsLines: ["  # hello  ", " "],
                ThinTagThreshold: 5,
                LlmsTxt: true),
            Publication = new PublicationSettings(true, " WWW.Example.COM ")
        };

        var (normalized, problems) = Normalize(policy);

        problems.ShouldBeEmpty();
        normalized.Site!.Groups.ShouldBe(new Dictionary<string, bool> { ["ai-training"] = true });
        normalized.Site.Crawlers!.Keys.ShouldBe(["GPTBot", "MyBot"], ignoreOrder: true);
        normalized.Site.Disallow.ShouldBe(["/search", "/drafts/"]);
        normalized.Site.RobotsLines.ShouldBe(["# hello"]);
        normalized.Site.ThinTagThreshold.ShouldBe(5);
        normalized.Site.LlmsTxt.ShouldBeTrue();
        normalized.Publication.ShouldBe(new PublicationSettings(true, "www.example.com"));
    }

    [Fact]
    public void Validation_reports_every_problem_of_the_site_settings()
    {
        var policy = StarterPolicy.Create() with
        {
            Site = new SiteSettings(
                Groups: new Dictionary<string, bool> { ["robots"] = true },
                Crawlers: new Dictionary<string, bool> { ["bad bot"] = false },
                Disallow: ["/a b", "//elsewhere"],
                RobotsLines: [new string('x', 501)],
                ThinTagThreshold: -1),
            Publication = new PublicationSettings(false, "https://www.example.com/")
        };

        var (_, problems) = Normalize(policy);

        problems.Count.ShouldBe(7);
        problems.ShouldContain(p => p.Contains("'robots' is not a crawler group"));
        problems.ShouldContain(p => p.Contains("'bad bot' is not a crawler's user-agent token"));
        problems.ShouldContain(p => p.Contains("'/a b' is not a path"));
        problems.ShouldContain(p => p.Contains("'//elsewhere' is not a path"));
        problems.ShouldContain(p => p.Contains("longer than 500 characters"));
        problems.ShouldContain(p => p.Contains("thin-tag threshold is -1"));
        problems.ShouldContain(p => p.Contains("'https://www.example.com/' is not a host name"));
    }

    [Fact]
    public void The_profile_keeps_the_home_page_description_and_its_own_host()
    {
        var policy = StarterPolicy.Create() with
        {
            Profiles = new Dictionary<string, PublicationProfile> { ["ar"] = new(Description: "  أخبار اليوم  ", PrimaryHost: "AR.example.com") }
        };

        var (normalized, problems) = Normalize(policy);

        problems.ShouldBeEmpty();
        normalized.Profiles["ar"].Description.ShouldBe("أخبار اليوم");
        normalized.Profiles["ar"].PrimaryHost.ShouldBe("ar.example.com");
        Normalize(policy with { Profiles = new Dictionary<string, PublicationProfile> { ["en"] = new(Description: new string('d', 501)) } })
            .Problems.ShouldHaveSingleItem().ShouldContain("description is longer than 500");
    }

    [Fact]
    public void A_version_saved_before_them_reads_as_the_starter_settings_and_no_AMP()
    {
        var old = PolicyJson.Read("""{"rules":[],"profiles":{},"linking":{"enabled":true,"maxLinks":10}}""");

        old.Site.ShouldBeNull();
        old.Publication.ShouldBeNull();
        old.EffectiveSite.ShouldBe(SiteSettings.Starter);
        old.EffectivePublication.Amp.ShouldBeFalse();
    }

    [Fact]
    public void The_site_settings_are_stored_and_read_back()
    {
        var policy = StarterPolicy.Create() with
        {
            Site = new SiteSettings(new Dictionary<string, bool> { ["ai-training"] = true }, new Dictionary<string, bool> { ["GPTBot"] = false },
                ["/search"], ["# x"], 4, true),
            Publication = new PublicationSettings(true, "www.example.com")
        };

        var read = PolicyJson.Read(PolicyJson.Write(policy));

        PolicyJson.Write(read).ShouldBe(PolicyJson.Write(policy));
        read.EffectiveSite.Allows(CrawlerCatalog.Find("GPTBot")!).ShouldBeFalse();
        read.EffectiveSite.AllowsTraining.ShouldBeTrue();
        read.EffectivePublication.ShouldBe(new PublicationSettings(true, "www.example.com"));
    }

    [Fact]
    public void The_starter_policy_has_tag_pages_site_settings_and_no_AMP()
    {
        var starter = StarterPolicy.Create();

        starter.Linking!.TagPrefix.ShouldBe("/tags");
        starter.Site.ShouldBe(SiteSettings.Starter);
        starter.Publication.ShouldBe(new PublicationSettings(false, null));
    }

    [Theory]
    [InlineData("/en/opinion/x", true)]     // a prefix left out, after the language
    [InlineData("/ar/opinion", true)]
    [InlineData("/opinion/x", true)]        // as written
    [InlineData("/en/opinions/x", false)]   // a whole segment only
    [InlineData("/en/news/opinion", false)]
    [InlineData("/search", true)]           // robots' paths match as crawlers match them: a prefix
    [InlineData("/searching", true)]
    [InlineData("/en/search", false)]
    [InlineData("/en/print/x.pdf", true)]   // robots' * and $
    [InlineData("/en/print/x.pdfa", false)]
    public void Addresses_are_left_out_of_the_sitemaps_by_prefix(string path, bool leftOut)
    {
        var site = new SiteSettings(Disallow: ["/search", "/*/print/*.pdf$"], SitemapLeaveOut: ["/opinion"]);

        site.LeavesOutOfSitemaps(path).ShouldBe(leftOut);
        SiteSettings.Starter.LeavesOutOfSitemaps(path).ShouldBeFalse();
    }

    [Fact]
    public void Sitemap_prefixes_are_stored_as_paths_and_wrong_ones_refused()
    {
        var (policy, problems) = Normalize(StarterPolicy.Create() with { Site = new SiteSettings(SitemapLeaveOut: ["opinion/", " /press ", "/opinion", ""]) });

        problems.ShouldBeEmpty();
        policy.Site!.SitemapLeaveOut.ShouldBe(["/opinion", "/press"]);

        var (kinds, none) = Normalize(StarterPolicy.Create() with
        {
            Site = new SiteSettings(NewsSitemapLeaveOutKinds: [" Post.Recipe ", "post.recipe", ""])
        });
        none.ShouldBeEmpty();
        kinds.Site!.NewsSitemapLeaveOutKinds.ShouldBe(["post.recipe"]);
        Normalize(StarterPolicy.Create() with { Site = new SiteSettings(NewsSitemapLeaveOutKinds: ["a kind"]) }).Problems.ShouldNotBeEmpty();

        var (_, wrong) = Normalize(StarterPolicy.Create() with { Site = new SiteSettings(SitemapLeaveOut: ["/", "/a b", "/x?y", "/*.pdf", "/a//b"]) });
        wrong.Count.ShouldBe(5);
        wrong.ShouldAllBe(p => p.StartsWith("Sitemaps:"));
        (Normalize(StarterPolicy.Create() with { Site = new SiteSettings(SitemapLeaveOut: [.. Enumerable.Range(0, 101).Select(n => $"/p{n}")]) }))
            .Problems.ShouldContain(p => p.Contains("at most 100"));
    }
}
