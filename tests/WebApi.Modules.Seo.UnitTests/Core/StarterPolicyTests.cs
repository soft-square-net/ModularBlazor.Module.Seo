namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Core;

/// <summary>The rule catalog and the starter policy of page-rules.md.</summary>
public class StarterPolicyTests
{
    private static readonly PolicyDocument Starter = StarterPolicy.Create();

    private static RuleSetting Rule(string key) => Starter.Rules.Single(r => r.Rule == key);

    [Fact]
    public void Every_rule_key_is_unique_and_well_formed()
    {
        var keys = RuleCatalog.BuiltIn.Select(r => r.Key).ToList();

        keys.ShouldBeUnique();
        keys.ShouldAllBe(k => PolicyText.KeyPattern().IsMatch(k));
        RuleCatalog.BuiltIn.ShouldAllBe(r => RuleGroups.All.Contains(r.Group));
        RuleCatalog.BuiltIn.SelectMany(r => r.Limits).ShouldAllBe(l => l.Starter >= 0 && l.Starter <= PolicyValidation.MaxLimit);
    }

    [Fact]
    public void The_starter_policy_names_every_built_in_rule_once()
    {
        Starter.Rules.Select(r => r.Rule).ShouldBe(RuleCatalog.BuiltIn.Select(r => r.Key));
        Starter.Profiles.ShouldBeEmpty();
    }

    [Fact]
    public void Only_missing_alternative_text_headline_description_and_a_tiny_lead_image_block()
    {
        Starter.Rules.Where(r => r.Level == SeoLevel.Blocks).Select(r => r.Rule).ShouldBe(
            ["lead-image-alt", "image-alt", "lead-image-min-width", "headline-required", "description-required"], ignoreOrder: true);
        Starter.Rules.Where(r => r.Level != SeoLevel.Blocks).ShouldAllBe(r => r.Level == SeoLevel.Warning);
    }

    [Fact]
    public void The_lead_image_alt_rule_reads_the_posts_imageAlt_value()
    {
        var rule = RuleCatalog.Find("lead-image-alt").ShouldNotBeNull();

        rule.Reads.ShouldBe(["image", "imageAlt"]);
        rule.StarterLevel.ShouldBe(SeoLevel.Blocks);
        rule.Group.ShouldBe(RuleGroups.Images);
    }

    [Fact]
    public void The_starter_limits_are_those_of_the_design()
    {
        Rule("lead-image-min-width").Limits!["minWidth"].ShouldBe(696);
        Rule("lead-image-width").Limits!["minWidth"].ShouldBe(1200);
        Rule("title-width").Limits!["maxPixels"].ShouldBe(580);
        Rule("news-headline-length").Limits!["maxChars"].ShouldBe(110);
        Rule("description-length").Limits.ShouldBe(new Dictionary<string, int> { ["minChars"] = 50, ["maxChars"] = 160, ["maxPixels"] = 920 });
        Rule("image-alt-quality").Limits!["maxChars"].ShouldBe(125);
        Rule("slug-length").Limits!["maxChars"].ShouldBe(75);
        Rule("subheading-gap").Limits!["words"].ShouldBe(300);
        Rule("paragraph-length").Limits!["words"].ShouldBe(150);
        Rule("headline-required").Limits.ShouldBeNull();
    }

    [Theory]
    [InlineData("post.news", 150)]
    [InlineData("post.article", 300)]
    [InlineData("post.review", 400)]
    [InlineData("post.photo-story", 0)]
    [InlineData("post.video", 0)]
    [InlineData("post.story", 0)]
    [InlineData("post.blog", 300)] // no starter minimum of its own: the rule's
    public void Thin_content_has_a_minimum_per_post_kind(string kind, int words)
    {
        var resolved = PolicyResolver.Resolve(Starter, RuleCatalog.BuiltIn, kind, "ar").Single(r => r.Rule == "body-min-words");

        resolved.Limits["words"].ShouldBe(words);
        resolved.Level.ShouldBe(SeoLevel.Warning);
    }

    [Theory]
    [InlineData("ar", 60, 200)]
    [InlineData("en", 50, 160)]
    [InlineData(null, 50, 160)]
    public void The_description_has_starter_limits_per_language_arabic_its_own(string? language, int min, int max)
    {
        var resolved = PolicyResolver.Resolve(Starter, RuleCatalog.BuiltIn, "post.news", language).Single(r => r.Rule == "description-length");

        resolved.Limits["minChars"].ShouldBe(min);
        resolved.Limits["maxChars"].ShouldBe(max);
        resolved.Limits["maxPixels"].ShouldBe(920); // pixels are fair to both: the same limit
    }

    [Fact]
    public void The_social_card_rules_and_the_lead_image_rule_are_warnings_with_their_limits()
    {
        Rule("og-set").Limits.ShouldBe(new Dictionary<string, int> { ["maxTitleChars"] = 90, ["maxDescriptionChars"] = 200, ["minImageWidth"] = 1200 });
        Rule("x-set").Limits.ShouldBe(new Dictionary<string, int> { ["maxTitleChars"] = 70, ["maxDescriptionChars"] = 200, ["minImageWidth"] = 600 });
        Rule("lead-image-required").Level.ShouldBe(SeoLevel.Warning);
        RuleCatalog.Find("og-set")!.Group.ShouldBe(RuleGroups.Social);
    }

    [Fact]
    public void The_starter_policy_is_valid()
    {
        var (normalized, problems) = PolicyValidation.Normalize(Starter, RuleCatalog.Find);

        problems.ShouldBeEmpty();
        PolicyJson.Write(normalized).ShouldBe(PolicyJson.Write(Starter));
    }
}
