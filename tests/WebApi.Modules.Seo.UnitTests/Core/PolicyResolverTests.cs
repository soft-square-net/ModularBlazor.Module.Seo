namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Core;

/// <summary>Which level and limits a rule has for a post kind and language: the most specific setting wins, value by value.</summary>
public class PolicyResolverTests
{
    private static readonly RuleDefinition Description = RuleCatalog.Find("description-length")!;

    private static Dictionary<string, int> Limits(params (string Key, int Value)[] limits) => limits.ToDictionary(l => l.Key, l => l.Value);

    private static readonly RuleSetting Setting = new("description-length", SeoLevel.Warning, Limits(("maxChars", 150)),
    [
        new RuleOverride(Language: "ar", Limits: Limits(("maxChars", 170), ("minChars", 60))),
        new RuleOverride(PostKind: "post.news", Level: SeoLevel.Blocks),
        new RuleOverride(PostKind: "post.news", Language: "ar", Limits: Limits(("maxChars", 180)))
    ]);

    private static ResolvedRule Resolve(string? kind, string? language) => PolicyResolver.Resolve(Setting, Description, kind, language);

    [Fact]
    public void Without_a_matching_override_the_rule_applies_and_unset_limits_take_their_default()
    {
        var resolved = Resolve("post.article", "en");

        resolved.Level.ShouldBe(SeoLevel.Warning);
        resolved.Limits.ShouldBe(Limits(("minChars", 50), ("maxChars", 150), ("maxPixels", 920)));
    }

    [Fact]
    public void A_language_override_changes_only_what_it_sets()
    {
        var resolved = Resolve("post.article", "ar");

        resolved.Level.ShouldBe(SeoLevel.Warning);
        resolved.Limits.ShouldBe(Limits(("minChars", 60), ("maxChars", 170), ("maxPixels", 920)));
    }

    [Fact]
    public void A_kind_override_beats_a_language_override_and_kind_and_language_beats_both()
    {
        var news = Resolve("post.news", "en");
        news.Level.ShouldBe(SeoLevel.Blocks);
        news.Limits["maxChars"].ShouldBe(150);

        var arabicNews = Resolve("post.news", "ar");
        arabicNews.Level.ShouldBe(SeoLevel.Blocks); // from the kind
        arabicNews.Limits["maxChars"].ShouldBe(180); // from kind and language
        arabicNews.Limits["minChars"].ShouldBe(60); // from the language
    }

    [Fact]
    public void No_kind_or_language_asked_for_means_the_rule_itself()
    {
        var resolved = Resolve(null, null);

        resolved.Level.ShouldBe(SeoLevel.Warning);
        resolved.Limits["maxChars"].ShouldBe(150);
    }

    [Fact]
    public void Rules_the_policy_does_not_name_take_their_starter_setting_and_unknown_rules_are_unavailable()
    {
        var policy = new PolicyDocument(
            [new RuleSetting("headline-required", SeoLevel.Off), new RuleSetting("ai.readability", SeoLevel.Warning)],
            new Dictionary<string, PublicationProfile>());

        var resolved = PolicyResolver.Resolve(policy, RuleCatalog.BuiltIn, "post.news", "en");

        resolved.Count.ShouldBe(RuleCatalog.BuiltIn.Count + 1);
        var headline = resolved.Single(r => r.Rule == "headline-required");
        headline.Level.ShouldBe(SeoLevel.Off);
        headline.FromPolicy.ShouldBeTrue();
        var description = resolved.Single(r => r.Rule == "description-required");
        description.Level.ShouldBe(SeoLevel.Blocks);
        description.FromPolicy.ShouldBeFalse();
        resolved.Single(r => r.Rule == "body-min-words").Limits["words"].ShouldBe(150); // the starter override for news
        var unknown = resolved.Single(r => r.Rule == "ai.readability");
        unknown.Available.ShouldBeFalse();
        resolved.Where(r => r.Rule != "ai.readability").ShouldAllBe(r => r.Available);
    }

    [Fact]
    public void Kind_and_language_are_matched_as_written_in_the_policy()
    {
        var resolved = PolicyResolver.Resolve(new PolicyDocument([Setting], new Dictionary<string, PublicationProfile>()),
            [Description], " POST.News ", "AR");

        resolved.Single().Limits["maxChars"].ShouldBe(180);
    }
}
