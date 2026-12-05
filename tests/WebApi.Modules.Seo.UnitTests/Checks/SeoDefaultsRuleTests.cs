using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary>
/// W9 P2: the title, description and social card rules check the values DynamicFields resolves with the post kind's
/// search and sharing defaults, so a post that relies on a default is not "missing" it, and a default that resolves too
/// long still warns.
/// </summary>
public class SeoDefaultsRuleTests
{
    private const string FitDescription =
        "The new line links Giza to New Cairo and will carry a million riders a day, the transport minister said on Sunday.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ResolvedSeoValue Own(string? value, string property) => new(value, ResolvedSeoValue.Post, property);
    private static ResolvedSeoValue Default(string value, string property, string? template = null) => new(value, ResolvedSeoValue.Default, property, template);
    private static ResolvedSeoValue Fallback(string? value, string property) => new(value, value is null ? "None" : "Fallback", property);

    /// <summary>What DynamicFields says for a post with no description, SEO title or card values of its own.</summary>
    private static ResolvedSeoCheck Resolved(string title, string description, string? image = "img-og") => new(
        Default(title, "seoTitle", "{headline} | {site}"),
        Default(description, "description", "{summary}"),
        Fallback("Cairo opens metro Line 4", "headline"),
        Fallback(description, "description"),
        image is null ? Fallback(null, "ogImage") : Default(image, "ogImage"));

    private static TestSources Sources(ResolvedSeoCheck? answer, params (string Key, object? Value)[] changes) => new()
    {
        Post = TestPosts.Post(TestPosts.GoodValues().With(changes), TestPosts.GoodBody()),
        SeoDefaults = (_, _, _) => answer
    };

    private static async Task<CheckResultDto> CheckAsync(TestSources sources) =>
        (await sources.Checker().CheckAsync("42", null, null, Ct)).Value;

    [Fact]
    public async Task A_post_that_relies_on_the_kinds_defaults_is_not_missing_its_description_or_card_image()
    {
        var sources = Sources(Resolved("Cairo opens metro Line 4 | Example News", FitDescription), ("description", null), ("image", null));

        var result = await CheckAsync(sources);

        result.Findings.ShouldNotContain(f => f.Rule == "description-required");
        result.Findings.ShouldNotContain(f => f.Rule == "description-length");
        result.Findings.ShouldNotContain(f => f.Rule == "og-set" || f.Rule == "x-set");
        result.Findings.ShouldNotContain(f => f.Rule == "title-width");
        result.Notes.ShouldNotContain(n => n.Contains("img-og")); // the kind's image was measured
        sources.SeoDefaultsAsked.Single().Culture.ShouldBe("en");
    }

    [Fact]
    public async Task Without_the_defaults_the_same_post_is_missing_them()
    {
        var sources = Sources(null, ("description", null), ("image", null));
        sources.SeoDefaults = null; // a DynamicFields without the route: nothing is asked

        var result = await CheckAsync(sources);

        result.Findings.ShouldContain(f => f.Rule == "description-required");
        result.Findings.ShouldContain(f => f.Rule == "og-set" && f.Where.Property == "ogImage");
        sources.SeoDefaultsAsked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_default_that_resolves_too_long_still_warns_and_says_where_it_came_from()
    {
        var longTitle = string.Join(' ', Enumerable.Repeat("Cairo opens metro Line 4", 5)) + " | Example News";
        var longDescription = string.Join(' ', Enumerable.Repeat(FitDescription, 3));
        var sources = Sources(Resolved(longTitle, longDescription), ("description", null));

        var result = await CheckAsync(sources);

        var title = result.Findings.Single(f => f.Rule == "title-width");
        title.Where.Property.ShouldBe("seoTitle");
        title.Message.ShouldContain("post kind's default ({headline} | {site})");
        title.Fix!.ShouldContain("kind's default title");

        var description = result.Findings.Single(f => f.Rule == "description-length");
        description.Message.ShouldContain("from the post kind's default {summary}");
        description.Fix!.ShouldContain("kind's default description");
        result.Findings.ShouldNotContain(f => f.Rule == "description-required");

        // The card falls back to the description from the default: its fix points to the default too.
        var card = result.Findings.First(f => f.Rule == "og-set" && f.Where.Property == "description");
        card.Fix!.ShouldContain("kind's default");
    }

    [Fact]
    public async Task The_posts_own_values_are_checked_when_it_has_them()
    {
        // DynamicFields says the post's own description wins; its own short description is what is measured.
        var answer = Resolved("Cairo opens metro Line 4 | Example News", "Short.") with { Description = Own("Short.", "description") };
        var sources = Sources(answer, ("description", "Short."));

        var result = await CheckAsync(sources);

        var finding = result.Findings.Single(f => f.Rule == "description-length");
        finding.Message.ShouldNotContain("default");
        finding.Fix.ShouldBe("Say more about the post in the description.");
    }

    [Fact]
    public async Task A_small_fallback_image_of_the_kind_warns_at_the_kinds_image()
    {
        var sources = Sources(Resolved("Cairo opens metro Line 4", FitDescription, image: "img-small"), ("image", null));

        var result = await CheckAsync(sources);

        var finding = result.Findings.First(f => f.Rule == "og-set" && f.Measure is not null);
        finding.Where.Property.ShouldBe("ogImage");
        finding.Fix!.ShouldContain("fallback image for the kind");
    }

    [Fact]
    public async Task Without_an_answer_the_posts_own_values_are_checked_and_a_note_says_so()
    {
        var sources = Sources(null, ("description", null));

        var result = await CheckAsync(sources);

        result.Findings.ShouldContain(f => f.Rule == "description-required");
        result.Notes.ShouldContain(n => n.Contains("search and sharing defaults"));
    }

    [Fact]
    public async Task Arabic_messages_name_the_default()
    {
        var longDescription = string.Join(' ', Enumerable.Repeat(FitDescription, 3));
        var sources = Sources(Resolved("Cairo opens metro Line 4", longDescription), ("description", null));
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new("ar");
        try
        {
            var result = await CheckAsync(sources);
            result.Findings.Single(f => f.Rule == "description-length").Message.ShouldContain("القالب الافتراضي لنوع المنشور");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }
}
