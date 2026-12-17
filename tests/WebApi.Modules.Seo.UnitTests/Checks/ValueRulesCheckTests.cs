using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using static soft.square.net.WebApi.Modules.Seo.Tests.Checks.TestPosts;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary>
/// The rules that read a post's values read them as its fields' value rules leave them (DynamicFields'
/// docs/field-rules.md), as the renderer does: a value its "show when" rule hides is empty, whatever is stored for it, and
/// a calculated value is the computed one. The news kind here has a switch, <c>show</c>, for the conditions to read.
/// </summary>
public class ValueRulesCheckTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ValueRules WhenShown = new(VisibleWhen: new ValueCondition([new ValueTest("show", TestOperator.Is, ["true"])]));

    private static ValueRules Calculated(string formula) => new(Formula: formula);

    /// <summary>DynamicFields with these rules on values of <paramref name="field"/>, and a <c>show</c> switch beside them.</summary>
    private static TestSources Sources(string field, params (string Key, ValueRules Rules)[] rules)
    {
        var catalog = Catalog();
        var made = catalog.Field(field, 1)!;
        catalog.Add(made with
        {
            Properties =
            [
                .. made.Properties.Select(p => rules.FirstOrDefault(r => r.Key == p.Key).Rules is { } own ? p with { Rules = own } : p),
                new RenderProperty("show", "Show", PropertyKind.Boolean)
            ]
        });
        return new TestSources { Catalog = catalog };
    }

    private static TestSources News(params (string Key, ValueRules Rules)[] rules) => Sources("post.news", rules);

    private static async Task<CheckResultDto> CheckAsync(TestSources sources, SourcePost post, string? culture = null)
    {
        sources.Post = post;
        var result = await sources.Checker().CheckAsync("42", null, culture, Ct);
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Concat(result.ValidationErrors.Select(e => e.ErrorMessage))));
        return result.Value;
    }

    private static Task<CheckResultDto> CheckAsync(TestSources sources, Dictionary<string, object?> values) =>
        CheckAsync(sources, Post(values, GoodBody()));

    private static IReadOnlyList<CheckFindingDto> Of(CheckResultDto result, string rule) => [.. result.Findings.Where(f => f.Rule == rule)];

    private static CheckFindingDto One(CheckResultDto result, string rule) => Of(result, rule).ShouldHaveSingleItem();

    // ---- Description ----

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_description_its_show_when_rule_hides_is_missing(string culture)
    {
        var result = await CheckAsync(News(("description", WhenShown)), Post(GoodValues(culture).With(("show", false)), GoodBody(culture)));

        One(result, "description-required").Level.ShouldBe(SeoLevel.Blocks);
        result.Passed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_description_its_show_when_rule_hides_is_not_measured()
    {
        var result = await CheckAsync(News(("description", WhenShown)), GoodValues().With(("show", false), ("description", "Line 4 opens.")));

        Of(result, "description-length").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_description_is_checked_as_before_while_its_show_when_rule_holds()
    {
        var sources = News(("description", WhenShown));

        (await CheckAsync(sources, GoodValues().With(("show", true)))).Findings.ShouldBeEmpty();
        One(await CheckAsync(sources, GoodValues().With(("show", true), ("description", "Line 4 opens."))), "description-length")
            .Measure.ShouldBe(new CheckMeasureDto(13, 50, "characters"));
    }

    [Fact]
    public async Task A_calculated_description_is_there_without_a_stored_value()
    {
        var sources = News(("description", Calculated("concat(headline, \", the new line that links Giza to New Cairo, opens on Sunday.\")")));

        var result = await CheckAsync(sources, GoodValues().With(("description", null)));

        Of(result, "description-required").ShouldBeEmpty();
        Of(result, "description-length").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_calculated_description_is_measured_as_computed_not_as_stored()
    {
        // The stored description fits; the one the page shows is 13 characters.
        var result = await CheckAsync(News(("description", Calculated("\"Line 4 opens.\""))), GoodValues());

        One(result, "description-length").Measure.ShouldBe(new CheckMeasureDto(13, 50, "characters"));
    }

    [Fact]
    public async Task A_calculated_description_that_comes_out_empty_is_missing()
    {
        // Calculated from a value the post does not have, whatever is stored for it.
        var result = await CheckAsync(News(("description", Calculated("author"))), GoodValues().With(("author", null)));

        One(result, "description-required").Level.ShouldBe(SeoLevel.Blocks);
    }

    // ---- Headline and title ----

    [Fact]
    public async Task A_headline_its_show_when_rule_hides_is_missing()
    {
        var result = await CheckAsync(News(("headline", WhenShown)), GoodValues().With(("show", false)));

        One(result, "headline-required").Level.ShouldBe(SeoLevel.Blocks);
        One(result, "heading-structure").Measure.ShouldBe(new CheckMeasureDto(0, 1, "headings")); // as the rendered page has it
    }

    [Fact]
    public async Task A_calculated_headline_is_the_one_checked()
    {
        var headline = "Cairo opens metro Line 4 as the population of the city passes twenty million people and its suburbs keep on growing fast";
        var result = await CheckAsync(News(("headline", Calculated($"\"{headline}\""))), GoodValues());

        One(result, "news-headline-length").Measure.ShouldBe(new CheckMeasureDto(headline.Length, 110, "characters"));
    }

    [Fact]
    public async Task A_seo_title_its_show_when_rule_hides_leaves_the_headline_to_be_measured()
    {
        var wide = "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW";
        var result = await CheckAsync(News(("seoTitle", WhenShown)),
            GoodValues().With(("show", false), ("headline", "Cairo opens metro Line 4 as the city's population passes twenty million people"), ("seoTitle", "Line 4 opens")));

        One(result, "title-width").Where.Property.ShouldBe("headline");
        Of(await CheckAsync(News(("seoTitle", WhenShown)), GoodValues().With(("show", false), ("seoTitle", wide))), "title-width").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_calculated_seo_title_is_measured_as_computed()
    {
        var result = await CheckAsync(News(("seoTitle", Calculated("\"WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW\""))), GoodValues().With(("seoTitle", "Line 4 opens")));

        One(result, "title-width").Where.Property.ShouldBe("seoTitle");
    }

    [Fact]
    public async Task The_kinds_default_title_is_measured_when_the_posts_seo_title_is_hidden()
    {
        // DynamicFields applies the rules too, so it answers with the kind's default for a hidden SEO title.
        var longTitle = string.Join(' ', Enumerable.Repeat("Cairo opens metro Line 4", 5)) + " | Example News";
        var sources = News(("seoTitle", WhenShown));
        var description = (string)GoodValues()["description"]!;
        sources.SeoDefaults = (_, _, _) => new ResolvedSeoCheck(
            new ResolvedSeoValue(longTitle, ResolvedSeoValue.Default, "seoTitle", "{headline} | {site}"),
            new ResolvedSeoValue(description, ResolvedSeoValue.Post, "description"),
            new ResolvedSeoValue("Cairo opens metro Line 4", "Fallback", "headline"),
            new ResolvedSeoValue(description, "Fallback", "description"),
            new ResolvedSeoValue("img-lead", "Fallback", "image"));

        var result = await CheckAsync(sources, GoodValues().With(("show", false), ("seoTitle", "Line 4 opens")));

        One(result, "title-width").Message.ShouldContain("post kind's default ({headline} | {site})");
    }

    // ---- Social cards ----

    [Fact]
    public async Task Social_card_texts_their_show_when_rules_hide_fall_back()
    {
        var sources = News(("ogTitle", WhenShown), ("xDescription", WhenShown));
        var values = GoodValues().With(("show", false), ("ogTitle", Words(30)[..95]), ("xDescription", Words(60)[..210]));

        var result = await CheckAsync(sources, values);

        Of(result, "og-set").ShouldBeEmpty();
        Of(result, "x-set").ShouldBeEmpty();
    }

    [Fact]
    public async Task Social_card_images_their_show_when_rules_hide_fall_back()
    {
        var sources = News(("ogImage", WhenShown), ("xImage", WhenShown));
        sources.Images["img-tiny"] = Image("img-tiny", 480, 270);

        var result = await CheckAsync(sources, GoodValues().With(("show", false), ("ogImage", "img-mid"), ("xImage", "img-tiny")));

        Of(result, "og-set").ShouldBeEmpty();
        Of(result, "x-set").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_calculated_social_card_title_is_measured_as_computed()
    {
        var title = Words(30)[..95];
        var result = await CheckAsync(News(("ogTitle", Calculated($"\"{title}\""))), GoodValues());

        One(result, "og-set").ShouldSatisfyAllConditions(f => f.Where.Property.ShouldBe("ogTitle"), f => f.Measure!.Value.ShouldBe(95));
    }

    // ---- Images ----

    [Fact]
    public async Task A_lead_image_its_show_when_rule_hides_is_missing_and_not_measured()
    {
        var result = await CheckAsync(News(("image", WhenShown)), GoodValues().With(("show", false), ("image", "img-small")));

        One(result, "lead-image-required").Where.Property.ShouldBe("image");
        Of(result, "lead-image-min-width").ShouldBeEmpty();
        Of(result, "lead-image-width").ShouldBeEmpty();
    }

    [Fact]
    public async Task Lead_image_alternative_text_its_show_when_rule_hides_is_missing()
    {
        var result = await CheckAsync(News(("imageAlt", WhenShown)), GoodValues().With(("show", false)));

        One(result, "lead-image-alt").Level.ShouldBe(SeoLevel.Blocks);
    }

    [Fact]
    public async Task Calculated_lead_image_alternative_text_is_the_one_checked()
    {
        var result = await CheckAsync(News(("imageAlt", Calculated("concat(\"Image of \", author)"))), GoodValues().With(("imageAlt", null)));

        Of(result, "lead-image-alt").ShouldBeEmpty();
        One(result, "image-alt-quality").Message.ShouldContain("starts by saying");
    }

    [Fact]
    public async Task A_blocks_alternative_text_its_show_when_rule_hides_is_missing()
    {
        var block = new SourceNode("i2", "block.image", 1, J(new { image = "img-body", alt = "A new platform", show = false }), default, null);

        var result = await CheckAsync(Sources("block.image", ("alt", WhenShown)), Post(GoodValues(), [.. GoodBody()[..3], block]));

        One(result, "image-alt").Where.ShouldBe(new CheckWhereDto("i2", "alt", "en"));
    }

    [Fact]
    public async Task A_blocks_image_its_show_when_rule_hides_needs_no_alternative_text()
    {
        // No image block of GoodBody here: the switch is on the field, so it would hide that one too.
        var block = new SourceNode("i2", "block.image", 1, J(new { image = "img-body", show = false }), default, null);

        var result = await CheckAsync(Sources("block.image", ("image", WhenShown)), Post(GoodValues(), [.. GoodBody()[..3], block]));

        Of(result, "image-alt").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_blocks_calculated_alternative_text_is_the_one_checked()
    {
        var block = new SourceNode("i2", "block.image", 1, J(new { image = "img-body", caption = "Giza station", alt = "A new platform" }), default, null);

        var result = await CheckAsync(Sources("block.image", ("alt", Calculated("caption"))), Post(GoodValues(), [.. GoodBody()[..3], block]));

        One(result, "image-alt-quality").ShouldSatisfyAllConditions(
            f => f.Message.ShouldContain("repeats the caption"), f => f.Where.ShouldBe(new CheckWhereDto("i2", "alt", "en")));
    }

    [Fact]
    public async Task Values_of_a_block_inside_a_section_are_read_with_their_rules_too()
    {
        var block = new SourceNode("i2", "block.image", 1, J(new { image = "img-body", alt = "A new platform", show = false }), default, null);

        var result = await CheckAsync(Sources("block.image", ("alt", WhenShown)), Post(GoodValues(), [.. GoodBody()[..3], Section("s", "Stations", block)]));

        One(result, "image-alt").Where.Content.ShouldBe("i2");
    }

    // ---- Keywords ----

    [Fact]
    public async Task A_keyword_its_show_when_rule_hides_is_not_on_the_post()
    {
        var sources = News(("keywords", WhenShown));
        sources.Post = Post(GoodValues().With(("show", false), ("keywords", new[] { "101" })), GoodBody());

        var result = (await sources.Checker(directory: TestDirectory.Cairo()).CheckAsync("42", null, null, Ct)).Value;

        Of(result, "strong-match-missing").Select(f => f.Message).ShouldBe(
            ["“Cairo” appears 20 times but isn't a keyword.", "“metro Line” appears 20 times but isn't a keyword."]);
    }

    [Fact]
    public async Task A_keyword_its_show_when_rule_hides_is_not_linked()
    {
        var sources = News(("keywords", WhenShown));
        sources.Concepts = new()
        {
            ["101"] = new PostConcept("101", "metro", [new PostConceptNames("en", "metro", ["metro line"])], []),
            ["102"] = new PostConcept("102", "cairo", [new PostConceptNames("en", "Cairo")], [])
        };

        var result = await CheckAsync(sources, GoodValues().With(("show", false), ("keywords", new[] { "101" }), ("about", new[] { "102" })));

        result.KeywordLinks.Select(l => l.ConceptId).ShouldBe(["102"]);
    }

    [Fact]
    public async Task The_posts_keyword_link_switch_is_read_with_its_rules()
    {
        var catalog = Catalog();
        var news = catalog.Field("post.news", 1)!;
        catalog.Add(news with
        {
            Properties =
            [
                .. news.Properties, new RenderProperty("show", "Show", PropertyKind.Boolean),
                new RenderProperty("keywordLinks", "Keyword links", PropertyKind.Boolean) { Rules = WhenShown }
            ]
        });
        var sources = new TestSources { Catalog = catalog };
        sources.Concepts = new() { ["102"] = new PostConcept("102", "cairo", [new PostConceptNames("en", "Cairo")], []) };
        var values = GoodValues().With(("about", new[] { "102" }), ("keywordLinks", false));

        (await CheckAsync(sources, values.With(("show", true)))).KeywordLinks.ShouldBeEmpty();
        // Hidden, the switch says nothing, and links are on unless a post turns them off.
        (await CheckAsync(sources, values.With(("show", false)))).KeywordLinks.Select(l => l.ConceptId).ShouldBe(["102"]);
    }

    [Fact]
    public async Task The_text_read_for_suggestions_has_the_values_as_their_rules_leave_them()
    {
        var sources = News(("description", WhenShown), ("headline", Calculated("\"Line 4 opens\"")));
        sources.Post = Post(GoodValues().With(("show", false)), GoodBody());

        var read = await sources.Checker().ReadTextAsync("42", null, Ct);

        read.IsSuccess.ShouldBeTrue(string.Join("; ", read.Errors));
        read.Value.Headline.ShouldBe("Line 4 opens");
        read.Value.Description.ShouldBeNull();
    }

    [Fact]
    public async Task The_concepts_read_for_suggestions_leave_out_a_hidden_keyword_value()
    {
        var sources = News(("keywords", WhenShown));
        sources.Post = Post(GoodValues().With(("show", false), ("keywords", new[] { "101" }), ("about", new[] { "102" })), GoodBody());

        var read = await sources.Checker().ReadTextAsync("42", null, Ct);

        read.IsSuccess.ShouldBeTrue(string.Join("; ", read.Errors));
        read.Value.Named.Keys.ShouldBe(["102"]);
    }

    // ---- Rich results ----

    [Fact]
    public async Task The_rich_result_is_asked_about_the_values_as_their_rules_leave_them()
    {
        // DynamicFields' rich-result route builds the JSON-LD from the values it is sent, without applying the rules itself.
        var sources = News(("description", WhenShown), ("author", Calculated("\"The newsroom\"")));

        await CheckAsync(sources, GoodValues().With(("show", false)));

        var asked = sources.RichResultPost.ShouldNotBeNull().Content;
        asked.TryGetProperty("description", out _).ShouldBeFalse();
        asked.GetProperty("author").GetString().ShouldBe("The newsroom");
        asked.GetProperty("headline").GetString().ShouldBe("Cairo opens metro Line 4");
    }

    // ---- Translations ----

    private static SourcePost Translated(Dictionary<string, object?> original, Dictionary<string, object> arabic) =>
        Post(original, GoodBody(), translations: [Translation("ar", arabic)],
            slugs: new Dictionary<string, string> { ["en"] = "cairo-metro", ["ar"] = "مترو-القاهرة" });

    private static Dictionary<string, object> ArabicWithoutDescription() => new()
    {
        ["headline"] = GoodValues("ar")["headline"]!,
        ["imageAlt"] = GoodValues("ar")["imageAlt"]!
    };

    [Fact]
    public async Task A_translation_needs_no_description_the_original_hides()
    {
        var result = await CheckAsync(News(("description", WhenShown)), Translated(GoodValues().With(("show", false)), ArabicWithoutDescription()), "ar");

        Of(result, "translation-complete").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_translation_needs_no_description_that_is_hidden_in_its_own_language()
    {
        // The rule reads the headline, and the Arabic headline does not name Cairo in Latin letters.
        var rule = new ValueRules(VisibleWhen: new ValueCondition([new ValueTest("headline", TestOperator.Contains, ["Cairo"])]));

        var result = await CheckAsync(News(("description", rule)), Translated(GoodValues(), ArabicWithoutDescription()), "ar");

        Of(result, "translation-complete").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_translation_has_nothing_to_write_for_a_calculated_description()
    {
        var sources = News(("description", Calculated("concat(headline, \" — \", author)")));

        var result = await CheckAsync(sources, Translated(GoodValues(), ArabicWithoutDescription()), "ar");

        Of(result, "translation-complete").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_translation_still_needs_a_description_that_shows()
    {
        var result = await CheckAsync(News(("description", WhenShown)), Translated(GoodValues().With(("show", true)), ArabicWithoutDescription()), "ar");

        One(result, "translation-complete").Where.Property.ShouldBe("description");
    }
}
