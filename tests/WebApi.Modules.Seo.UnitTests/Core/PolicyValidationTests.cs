using System.Text.Json;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Core;

/// <summary>What a policy may hold, and the one way it is stored.</summary>
public class PolicyValidationTests
{
    private static readonly IReadOnlyDictionary<string, PublicationProfile> NoProfiles = new Dictionary<string, PublicationProfile>();

    private static (PolicyDocument Policy, IReadOnlyList<string> Problems) Check(IReadOnlyList<RuleSetting> rules,
        IReadOnlyDictionary<string, PublicationProfile>? profiles = null) =>
        PolicyValidation.Normalize(new PolicyDocument(rules, profiles ?? NoProfiles), RuleCatalog.Find);

    private static (PolicyDocument Policy, IReadOnlyList<string> Problems) Check(string language, PublicationProfile profile) =>
        Check([], new Dictionary<string, PublicationProfile> { [language] = profile });

    [Fact]
    public void Keys_and_languages_are_stored_in_lower_case()
    {
        var (policy, problems) = Check(
            [new RuleSetting(" Body-Min-Words ", SeoLevel.Warning, null, [new RuleOverride("POST.News", "AR", Limits: new Dictionary<string, int> { ["words"] = 200 })])],
            new Dictionary<string, PublicationProfile> { ["EN"] = new(Name: "  The Daily  ") });

        problems.ShouldBeEmpty();
        var rule = policy.Rules.ShouldHaveSingleItem();
        rule.Rule.ShouldBe("body-min-words");
        rule.Overrides!.ShouldHaveSingleItem().ShouldBe(new RuleOverride("post.news", "ar", null, rule.Overrides![0].Limits));
        policy.Profiles.Keys.ShouldBe(["en"]);
        policy.Profiles["en"].Name.ShouldBe("The Daily");
    }

    [Fact]
    public void Every_problem_is_reported()
    {
        var (_, problems) = Check(
        [
            new RuleSetting("Not a key!", SeoLevel.Warning),
            new RuleSetting("slug-length", SeoLevel.Warning, new Dictionary<string, int> { ["maxWords"] = 3 }),
            new RuleSetting("description-length", SeoLevel.Warning, new Dictionary<string, int> { ["maxChars"] = -1 }),
            new RuleSetting("headline-required", SeoLevel.Blocks),
            new RuleSetting("headline-required", SeoLevel.Off),
            new RuleSetting("title-width", SeoLevel.Warning, null, [new RuleOverride(Level: SeoLevel.Off)]),
            new RuleSetting("internal-link", SeoLevel.Warning, null, [new RuleOverride("post.news")]),
            new RuleSetting("link-text", SeoLevel.Warning, null,
                [new RuleOverride(Language: "ar", Level: SeoLevel.Off), new RuleOverride(Language: "AR", Level: SeoLevel.Blocks)]),
            new RuleSetting("title-style", (SeoLevel)7)
        ]);

        problems.Count.ShouldBe(8);
        problems.ShouldContain(p => p.Contains("'Not a key!' is not a rule key"));
        problems.ShouldContain(p => p.Contains("has no limit 'maxWords' (it takes maxChars)"));
        problems.ShouldContain(p => p.Contains("is -1"));
        problems.ShouldContain(p => p.Contains("'headline-required' is set twice"));
        problems.ShouldContain(p => p.Contains("names neither a post kind nor a language"));
        problems.ShouldContain(p => p.Contains("changes neither the level nor a limit"));
        problems.ShouldContain(p => p.Contains("overridden twice"));
        problems.ShouldContain(p => p.Contains("no level off, warning or blocks"));
    }

    [Fact]
    public void A_rule_no_installed_module_provides_is_kept_with_any_limits()
    {
        var (policy, problems) = Check([new RuleSetting("ai.readability", SeoLevel.Warning, new Dictionary<string, int> { ["grade"] = 9 })]);

        problems.ShouldBeEmpty();
        policy.Rules.ShouldHaveSingleItem().Limits!["grade"].ShouldBe(9);
    }

    [Fact]
    public void A_profile_is_cleaned_up()
    {
        var (policy, problems) = Check("ar", new PublicationProfile(
            Name: " الجريدة ",
            Logo: new ProfileImage("asset-1", "/api/storage/public/asset-1/600x600.png", 600, 600),
            SameAs: ["https://x.com/daily", " ", "https://X.com/daily", "https://www.wikidata.org/wiki/Q1"],
            PrimaryHost: "WWW.Example.com",
            TrustPages: new Dictionary<string, string> { ["ethicspolicy"] = "/about/ethics", ["masthead"] = "https://example.com/team", ["correctionsPolicy"] = " " },
            XHandle: "daily_news",
            GoogleNewsName: "  "));

        problems.ShouldBeEmpty();
        var profile = policy.Profiles["ar"];
        profile.Name.ShouldBe("الجريدة");
        profile.Logo!.AssetId.ShouldBe("asset-1");
        profile.SameAs.ShouldBe(["https://x.com/daily", "https://www.wikidata.org/wiki/Q1"]);
        profile.PrimaryHost.ShouldBe("www.example.com");
        profile.TrustPages.ShouldBe(new Dictionary<string, string> { ["ethicsPolicy"] = "/about/ethics", ["masthead"] = "https://example.com/team" });
        profile.XHandle.ShouldBe("@daily_news");
        profile.GoogleNewsName.ShouldBeNull();
        profile.AmpLogo.ShouldBeNull();
    }

    [Fact]
    public void A_profile_with_bad_parts_is_refused()
    {
        var (_, problems) = Check("en", new PublicationProfile(
            Name: new string('n', PolicyValidation.NameMaxLength + 1),
            Logo: new ProfileImage(null, "javascript:alert(1)"),
            SameAs: ["not a url", "ftp://example.com"],
            PrimaryHost: "https://www.example.com/",
            TrustPages: new Dictionary<string, string> { ["aboutUs"] = "https://example.com", ["masthead"] = "//evil.example" },
            XHandle: "@this handle is far too long"));

        problems.Count.ShouldBe(8);
        problems.ShouldContain(p => p.Contains("not a host name"));
        problems.ShouldContain(p => p.Contains("'aboutUs' is not a trust page"));
        problems.ShouldContain(p => p.Contains("not an X handle"));
    }

    [Fact]
    public void A_language_must_look_like_one()
    {
        Check("english", new PublicationProfile(Name: "x")).Problems.ShouldHaveSingleItem().ShouldContain("not a language");
        Check("pt_BR", new PublicationProfile(Name: "x")).Policy.Profiles.Keys.ShouldBe(["pt-br"]);
    }

    [Fact]
    public void Levels_are_written_as_words_and_read_in_any_case()
    {
        var json = PolicyJson.Write(new PolicyDocument([new RuleSetting("image-alt", SeoLevel.Blocks)], NoProfiles));

        json.ShouldContain("\"level\":\"blocks\"");
        json.ShouldNotContain("overrides"); // nulls are left out
        PolicyJson.Read(json.Replace("\"blocks\"", "\"Blocks\"")).Rules.Single().Level.ShouldBe(SeoLevel.Blocks);
    }

    [Fact]
    public void A_stored_policy_with_parts_this_release_does_not_know_still_opens()
    {
        var policy = PolicyJson.Read("""{"rules":[{"rule":"image-alt","level":"warning","since":3}],"robots":{"ai":"blocked"}}""");

        policy.Rules.Single().Level.ShouldBe(SeoLevel.Warning);
        policy.Profiles.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_level_does_not_open()
    {
        Should.Throw<JsonException>(() => PolicyJson.Read("""{"rules":[{"rule":"image-alt","level":"loud"}]}"""));
    }
}
