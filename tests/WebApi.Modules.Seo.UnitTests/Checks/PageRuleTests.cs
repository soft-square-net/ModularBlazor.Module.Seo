using System.Globalization;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using static soft.square.net.WebApi.Modules.Seo.Tests.Checks.TestPosts;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary>
/// Every built-in page rule (page-rules.md), on posts rendered by DynamicFields' real renderer, in English and Arabic,
/// with the starter policy's levels and limits.
/// </summary>
public class PageRuleTests
{
    private readonly TestSources _sources = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<CheckResultDto> CheckAsync(SourcePost post, string? culture = null, PolicyDocument? policy = null)
    {
        _sources.Post = post;
        var result = await _sources.Checker(policy).CheckAsync(post.Id.ToString(CultureInfo.InvariantCulture), null, culture, Ct);
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Concat(result.ValidationErrors.Select(e => e.ErrorMessage))));
        return result.Value;
    }

    private static IReadOnlyList<CheckFindingDto> Of(CheckResultDto result, string rule) => [.. result.Findings.Where(f => f.Rule == rule)];

    private static CheckFindingDto One(CheckResultDto result, string rule) => Of(result, rule).ShouldHaveSingleItem();

    // ---- A good post ----

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_post_that_keeps_every_rule_has_no_findings(string culture)
    {
        var result = await CheckAsync(Good(culture));

        result.Findings.ShouldBeEmpty();
        result.Passed.ShouldBeTrue();
        result.PolicyVersion.ShouldBe(0);
        result.Post.ShouldBe(new CheckedPostDto("42", 3, culture, "post.news"));
        result.Notes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rules_no_check_measures_yet_are_listed_as_not_checked()
    {
        var result = await CheckAsync(Good());

        result.NotChecked.ShouldBe(RuleCatalog.BuiltIn.Select(r => r.Key).Except(BuiltInPageRules.All.Select(r => r.Key)), ignoreOrder: true);
        result.NotChecked.ShouldContain("duplicate-title");
        result.NotChecked.ShouldNotContain("title-width");
    }

    [Fact]
    public void Every_page_rule_is_a_rule_of_the_catalog_with_the_limits_it_reads()
    {
        BuiltInPageRules.All.Select(r => r.Key).ShouldBeUnique();
        BuiltInPageRules.All.ShouldAllBe(r => RuleCatalog.Find(r.Key) != null);
    }

    // ---- Title ----

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task No_headline_blocks_and_leaves_the_page_without_an_h1(string culture)
    {
        var result = await CheckAsync(Post(GoodValues(culture).With(("headline", null)), GoodBody(culture)));

        var finding = One(result, "headline-required");
        finding.Level.ShouldBe(SeoLevel.Blocks);
        finding.Where.ShouldBe(new CheckWhereDto(null, "headline", culture));
        result.Passed.ShouldBeFalse();
        One(result, "heading-structure").Measure.ShouldBe(new CheckMeasureDto(0, 1, "headings"));
        result.Findings[0].Level.ShouldBe(SeoLevel.Blocks); // blocks first
    }

    [Fact]
    public async Task A_title_wider_than_580_px_is_a_warning_measured_in_pixels()
    {
        var headline = "Cairo opens metro Line 4 as the city's population passes twenty million people";
        var result = await CheckAsync(Post(GoodValues().With(("headline", headline)), GoodBody()));

        var finding = One(result, "title-width");
        finding.Level.ShouldBe(SeoLevel.Warning);
        finding.Where.Property.ShouldBe("headline");
        finding.Measure!.Unit.ShouldBe("pixels");
        finding.Measure.Value.ShouldBeInRange(670, 730);
        finding.Measure.Limit.ShouldBe(580);
        finding.Message.ShouldContain("px wide");
        result.Passed.ShouldBeTrue(); // a warning
    }

    [Fact]
    public async Task An_arabic_headline_of_the_same_length_fits_because_arabic_is_measured_separately()
    {
        const string arabic = "افتتاح الخط الرابع لمترو القاهرة مع تجاوز عدد سكان المدينة عشرين مليون نسمة"; // 75 characters, about 520 px
        var english = new string('a', 0) + "Cairo opens metro Line 4 as the city's population passes twenty millions"; // 72 characters

        Of(await CheckAsync(Post(GoodValues("ar").With(("headline", arabic)), GoodBody("ar"))), "title-width").ShouldBeEmpty();
        Of(await CheckAsync(Post(GoodValues().With(("headline", english)), GoodBody())), "title-width").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_seo_title_is_measured_instead_of_the_headline()
    {
        var wide = "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW";
        var result = await CheckAsync(Post(GoodValues().With(("seoTitle", wide)), GoodBody()));

        One(result, "title-width").Where.Property.ShouldBe("seoTitle");
        Of(await CheckAsync(Post(GoodValues().With(("headline", wide), ("seoTitle", "Line 4 opens")), GoodBody())), "title-width").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("en", 120)]
    [InlineData("ar", 115)]
    public async Task A_headline_over_110_characters_is_too_long_for_google_news(string culture, int length)
    {
        var headline = string.Concat(Enumerable.Repeat(culture == "ar" ? "خبر " : "news ", 40))[..(length - 1)] + "x";
        var result = await CheckAsync(Post(GoodValues(culture).With(("headline", headline)), GoodBody(culture)), culture);

        One(result, "news-headline-length").Measure.ShouldBe(new CheckMeasureDto(length, 110, "characters"));
    }

    // ---- Description ----

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task No_description_blocks(string culture)
    {
        var result = await CheckAsync(Post(GoodValues(culture).With(("description", null)), GoodBody(culture)));

        One(result, "description-required").Level.ShouldBe(SeoLevel.Blocks);
        Of(result, "description-length").ShouldBeEmpty();
        result.Passed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_short_description_is_a_warning()
    {
        var result = await CheckAsync(Post(GoodValues().With(("description", "Line 4 opens.")), GoodBody()));

        One(result, "description-length").Measure.ShouldBe(new CheckMeasureDto(13, 50, "characters"));
    }

    [Fact]
    public async Task Arabic_descriptions_have_their_own_starter_limits()
    {
        // 180 characters: over English's 160, within Arabic's 200 (Arabic is drawn narrower, 920 px either way).
        var arabic = Words(40, "ar")[..180];
        Of(await CheckAsync(Post(GoodValues("ar").With(("description", arabic)), GoodBody("ar"))), "description-length").ShouldBeEmpty();

        var english = Words(40)[..180];
        One(await CheckAsync(Post(GoodValues().With(("description", english)), GoodBody())), "description-length")
            .Measure.ShouldBe(new CheckMeasureDto(180, 160, "characters"));

        var longer = Words(50, "ar")[..210];
        One(await CheckAsync(Post(GoodValues("ar").With(("description", longer)), GoodBody("ar"))), "description-length")
            .Measure.ShouldBe(new CheckMeasureDto(210, 200, "characters"));
    }

    [Fact]
    public async Task A_description_within_160_characters_can_still_be_too_wide()
    {
        var wide = string.Join(' ', Enumerable.Repeat("WIDE MMMM", 15)); // 149 characters of capitals
        var finding = One(await CheckAsync(Post(GoodValues().With(("description", wide)), GoodBody())), "description-length");

        finding.Measure!.Unit.ShouldBe("pixels");
        finding.Measure.Limit.ShouldBe(920);
    }

    // ---- Images ----

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_lead_image_without_alternative_text_blocks(string culture)
    {
        // Storage's own alternative text does not count: the rule reads the post's imageAlt.
        _sources.Images["img-lead"] = Image("img-lead", 1600, 900, alt: "A train");
        var result = await CheckAsync(Post(GoodValues(culture).With(("imageAlt", null)), GoodBody(culture)));

        var finding = One(result, "lead-image-alt");
        finding.Level.ShouldBe(SeoLevel.Blocks);
        finding.Where.Property.ShouldBe("imageAlt");
        result.Passed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_body_image_without_alternative_text_blocks_and_says_which_block()
    {
        var result = await CheckAsync(Post(GoodValues(), [.. GoodBody(), ImageBlock("i2", "img-body", alt: null)]));

        One(result, "image-alt").Where.ShouldBe(new CheckWhereDto("i2", "alt", "en"));
        result.Passed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_body_image_may_take_its_alternative_text_from_storage()
    {
        _sources.Images["img-body"] = Image("img-body", 1200, 800, alt: "A platform");

        Of(await CheckAsync(Post(GoodValues(), [.. GoodBody(), ImageBlock("i2", "img-body", alt: null)])), "image-alt").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_video_thumbnail_needs_no_alternative_text(string culture)
    {
        // The player's poster: the page never draws it as an image, and the block has no value to write its text in.
        var result = await CheckAsync(Post(GoodValues(culture),
            [.. GoodBody(culture), VideoBlock("v1", "img-body"), Section("s1", culture == "ar" ? "الفيديو" : "Video", VideoBlock("v2", "img-mid"))]));

        Of(result, "image-alt").ShouldBeEmpty();
        result.Passed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_video_thumbnail_is_not_judged_by_the_alternative_text_storage_has()
    {
        _sources.Images["img-mid"] = Image("img-mid", 1000, 560, alt: "IMG_2041.jpg");

        Of(await CheckAsync(Post(GoodValues(), [.. GoodBody(), VideoBlock("v1", "img-mid")])), "image-alt-quality").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_gallery_image_without_alternative_text_blocks_beside_a_video()
    {
        var result = await CheckAsync(Post(GoodValues(),
            [.. GoodBody(), VideoBlock("v1", "img-mid"), Gallery("g1", ImageBlock("i2", "img-body", "A ticket hall"), ImageBlock("i3", "img-mid", alt: null))]));

        One(result, "image-alt").Where.ShouldBe(new CheckWhereDto("i3", "alt", "en"));
        result.Passed.ShouldBeFalse();
    }

    [Theory]
    [InlineData("IMG_2041.jpg", "file's name")]
    [InlineData("img-body", "file's name")]
    [InlineData("Image of a train at the platform", "starts by saying")]
    [InlineData("Giza station", "repeats the caption")]
    public async Task Weak_alternative_text_is_a_warning(string alt, string says)
    {
        var result = await CheckAsync(Post(GoodValues(), [.. GoodBody(), ImageBlock("i2", "img-body", alt, caption: "Giza station")]));

        var finding = One(result, "image-alt-quality");
        finding.Message.ShouldContain(says);
        finding.Where.ShouldBe(new CheckWhereDto("i2", "alt", "en"));
    }

    [Theory]
    [InlineData("صورة قطار على الرصيف")]
    [InlineData("صوره: قطار")]
    public async Task Arabic_alternative_text_that_starts_with_image_is_a_warning(string alt)
    {
        var result = await CheckAsync(Post(GoodValues("ar").With(("imageAlt", alt)), GoodBody("ar")));

        One(result, "image-alt-quality").Where.Property.ShouldBe("imageAlt");
    }

    [Fact]
    public async Task Alternative_text_over_125_characters_is_a_warning()
    {
        var result = await CheckAsync(Post(GoodValues().With(("imageAlt", Words(30)[..140])), GoodBody()));

        One(result, "image-alt-quality").Measure.ShouldBe(new CheckMeasureDto(140, 125, "characters"));
    }

    [Fact]
    public async Task A_lead_image_under_696_px_blocks_and_under_1200_px_warns()
    {
        var tiny = await CheckAsync(Post(GoodValues().With(("image", "img-small")), GoodBody()));
        One(tiny, "lead-image-min-width").Measure.ShouldBe(new CheckMeasureDto(640, 696, "pixels"));
        One(tiny, "lead-image-min-width").Level.ShouldBe(SeoLevel.Blocks);
        One(tiny, "lead-image-width").Measure.ShouldBe(new CheckMeasureDto(640, 1200, "pixels"));
        tiny.Passed.ShouldBeFalse();

        var small = await CheckAsync(Post(GoodValues().With(("image", "img-mid")), GoodBody()));
        Of(small, "lead-image-min-width").ShouldBeEmpty();
        One(small, "lead-image-width").Level.ShouldBe(SeoLevel.Warning);
        small.Passed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_lead_image_storage_does_not_know_is_not_measured_and_says_so()
    {
        var result = await CheckAsync(Post(GoodValues().With(("image", "img-gone")), GoodBody()));

        Of(result, "lead-image-min-width").ShouldBeEmpty();
        result.Notes.ShouldContain(n => n.Contains("img-gone") && n.Contains("lead-image-min-width"));
    }

    [Fact]
    public async Task No_lead_image_is_a_warning()
    {
        var result = await CheckAsync(Post(GoodValues().With(("image", null), ("imageAlt", null)), GoodBody()));

        One(result, "lead-image-required").Where.Property.ShouldBe("image");
        Of(result, "lead-image-alt").ShouldBeEmpty();
        One(result, "og-set").Where.Property.ShouldBe("ogImage");
    }

    // ---- Social cards ----

    [Fact]
    public async Task The_social_cards_fall_back_to_the_seo_values()
    {
        var result = await CheckAsync(Good());

        Of(result, "og-set").ShouldBeEmpty();
        Of(result, "x-set").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_social_card_image_narrower_than_its_limit_is_a_warning()
    {
        var result = await CheckAsync(Post(GoodValues().With(("ogImage", "img-mid")), GoodBody()));

        One(result, "og-set").Measure.ShouldBe(new CheckMeasureDto(1000, 1200, "pixels"));
        One(result, "og-set").Where.Property.ShouldBe("ogImage");
        // X falls back to the Open Graph image, and needs 600 px.
        Of(result, "x-set").ShouldBeEmpty();
        _sources.Images["img-tiny"] = Image("img-tiny", 480, 270);
        One(await CheckAsync(Post(GoodValues().With(("xImage", "img-tiny")), GoodBody())), "x-set").Measure.ShouldBe(new CheckMeasureDto(480, 600, "pixels"));
    }

    [Fact]
    public async Task Social_card_titles_and_descriptions_have_their_limits()
    {
        var values = GoodValues().With(("ogTitle", Words(30)[..95]), ("xDescription", Words(60)[..210]));
        var result = await CheckAsync(Post(values, GoodBody()));

        One(result, "og-set").ShouldSatisfyAllConditions(f => f.Where.Property.ShouldBe("ogTitle"), f => f.Measure!.Limit.ShouldBe(90));
        // X falls back to the Open Graph title: too long there too (70), and its own description is over 200.
        Of(result, "x-set").Select(f => f.Where.Property).ShouldBe(["ogTitle", "xDescription"], ignoreOrder: true);
    }

    // ---- Body ----

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_body_under_the_kinds_minimum_is_thin(string culture)
    {
        var result = await CheckAsync(Post(GoodValues(culture), [Paragraph("p1", Words(120, culture))]));

        One(result, "body-min-words").Measure.ShouldBe(new CheckMeasureDto(120, 150, "words"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_paragraph_of_plain_text_is_counted(string culture)
    {
        // The body migration makes the old plain body a paragraph's text: rich text with no <p> in it.
        var plain = new SourceNode("body-text", "block.paragraph", 1, J(new { text = Words(80, culture) }), default, null);

        var result = await CheckAsync(Post(GoodValues(culture), [plain, Paragraph("p2", Words(40, culture))]));

        One(result, "body-min-words").Measure.ShouldBe(new CheckMeasureDto(120, 150, "words"));
    }

    [Fact]
    public void Bare_text_keeps_its_place_in_the_reading_order()
    {
        var html = "<article data-df-field=\"post.news\"><div data-df-field=\"block.paragraph\"><div data-df-property=\"text\">First words here</div></div>"
                   + "<div data-df-field=\"block.paragraph\"><div data-df-property=\"text\"><p>Second</p></div></div></article>";

        var facts = PageFacts.Read(html, (field, property) => field == "block.paragraph" && property == "text");

        facts.Body.Select(p => p.Text).ShouldBe(["First words here", "Second"]);
        facts.BodyWords.ShouldBe(4);
    }

    [Fact]
    public async Task The_minimum_is_per_post_kind()
    {
        var body = new[] { Paragraph("p1", Words(100)), Heading("h", "More"), Paragraph("p2", Words(100)) };

        Of(await CheckAsync(Post(GoodValues(), body)), "body-min-words").ShouldBeEmpty(); // news: 150
        One(await CheckAsync(Post(GoodValues(), body, kind: "post.article")), "body-min-words").Measure!.Limit.ShouldBe(300);
        Of(await CheckAsync(Post(GoodValues(), [Paragraph("p1", "A gallery.")], kind: "post.photo-story")), "body-min-words").ShouldBeEmpty(); // 0
    }

    [Fact]
    public async Task Only_body_text_is_counted_not_captions_or_alternative_text()
    {
        var caption = Words(60);
        var result = await CheckAsync(Post(GoodValues(), [Paragraph("p1", Words(100)), ImageBlock("i1", "img-body", Words(20), caption)]));

        One(result, "body-min-words").Measure!.Value.ShouldBe(100);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Over_300_words_without_a_subheading_is_a_warning(string culture)
    {
        var result = await CheckAsync(Post(GoodValues(culture),
            [Paragraph("p1", Words(110, culture)), Paragraph("p2", Words(110, culture)), Paragraph("p3", Words(110, culture))]));

        var finding = One(result, "subheading-gap");
        finding.Measure.ShouldBe(new CheckMeasureDto(330, 300, "words"));
        finding.Where.Property.ShouldBe("body");
    }

    [Fact]
    public async Task A_heading_or_a_section_starts_a_new_stretch()
    {
        var withHeading = await CheckAsync(Post(GoodValues(),
            [Paragraph("p1", Words(110)), Paragraph("p2", Words(110)), Heading("h", "Next"), Paragraph("p3", Words(110))]));
        var withSection = await CheckAsync(Post(GoodValues(),
            [Paragraph("p1", Words(110)), Paragraph("p2", Words(110)), Section("s", "Next", Paragraph("p3", Words(110)))]));

        Of(withHeading, "subheading-gap").ShouldBeEmpty();
        Of(withSection, "subheading-gap").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_paragraph_over_150_words_is_a_warning_that_quotes_its_start()
    {
        var result = await CheckAsync(Post(GoodValues(), [Paragraph("p1", Words(160)), Heading("h", "Next"), Paragraph("p2", Words(40))]));

        var finding = One(result, "paragraph-length");
        finding.Measure.ShouldBe(new CheckMeasureDto(160, 150, "words"));
        finding.Message.ShouldContain("the metro line opens today across …");
    }

    // ---- Headings ----

    [Fact]
    public async Task An_h1_typed_into_the_body_is_made_a_subheading_by_the_renderer()
    {
        var result = await CheckAsync(Post(GoodValues(), [.. GoodBody(), new SourceNode("p9", "block.paragraph", 1, J(new { text = "<h1>Another title</h1>" }), default, null)]));

        Of(result, "heading-structure").ShouldBeEmpty();
    }

    [Fact]
    public void A_page_with_two_h1_headings_is_a_warning()
    {
        // Not a page DynamicFields' renderer writes (it keeps one h1), but one another display host could.
        var html = "<article data-df-field=\"post.news\"><h1>One</h1><h1>Two</h1><h2>Part</h2></article>";
        var post = PostLanguage.Of(Good(), null)!;
        var context = new CheckContext(post, Catalog().Field("post.news", 1)!, Catalog(), new DynamicFields.Rendering.Host.RenderSources(),
            new DynamicFields.Rendering.RenderedDisplay(html, null, false, new DynamicFields.Rendering.RenderReport()), PageFacts.Read(html, (_, _) => true));

        new soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules.HeadingStructure().Check(context, new Dictionary<string, int>()).ShouldHaveSingleItem()
            .Measure.ShouldBe(new CheckMeasureDto(2, 1, "headings"));
    }

    [Fact]
    public async Task A_skipped_heading_level_is_a_warning()
    {
        var result = await CheckAsync(Post(GoodValues(), [.. GoodBody(), new SourceNode("p9", "block.paragraph", 1, J(new { text = "<h4>Too deep</h4><p>Text.</p>" }), default, null)]));

        One(result, "heading-structure").Message.ShouldContain("<h4> after an <h2>");
    }

    [Fact]
    public async Task Headings_from_the_outline_never_skip()
    {
        var result = await CheckAsync(Post(GoodValues(), [.. GoodBody(), Section("s", "Part", Section("t", "Inner", Paragraph("p", "Text.")))]));

        Of(result, "heading-structure").ShouldBeEmpty();
    }

    // ---- Slug ----

    [Fact]
    public async Task A_slug_over_75_characters_is_a_warning()
    {
        var slug = string.Join('-', Enumerable.Repeat("metro", 14)); // 83
        var result = await CheckAsync(Post(GoodValues(), GoodBody(), slugs: new Dictionary<string, string> { ["en"] = slug }));

        One(result, "slug-length").Measure.ShouldBe(new CheckMeasureDto(83, 75, "characters"));
    }

    [Fact]
    public async Task An_arabic_slug_is_counted_in_letters_not_in_its_escaped_form()
    {
        var slug = Uri.EscapeDataString("افتتاح-الخط-الرابع-لمترو-القاهرة"); // 32 letters, 170+ escaped
        var result = await CheckAsync(Post(GoodValues("ar"), GoodBody("ar"), slugs: new Dictionary<string, string> { ["ar"] = slug }));

        Of(result, "slug-length").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_kind_whose_address_ends_with_the_public_id_has_no_slug_to_measure()
    {
        var slug = string.Join('-', Enumerable.Repeat("metro", 14)); // 83, but not in the address
        var result = await CheckAsync(Post(GoodValues(), GoodBody(), slugs: new Dictionary<string, string> { ["en"] = slug }) with
        {
            UrlPattern = "{urlPrefix}/{year}/{month}/{day}/{publicId}"
        });

        Of(result, "slug-length").ShouldBeEmpty();
    }

    // ---- Translations ----

    private static SourcePost Translated(Dictionary<string, object> arabic, bool arabicSlug = true, Dictionary<string, object?>? original = null) =>
        Post(original ?? GoodValues(), GoodBody(), translations: [Translation("ar", arabic)],
            slugs: arabicSlug
                ? new Dictionary<string, string> { ["en"] = "cairo-metro", ["ar"] = "مترو-القاهرة" }
                : new Dictionary<string, string> { ["en"] = "cairo-metro" });

    private static Dictionary<string, object> FullArabic() => new()
    {
        ["headline"] = GoodValues("ar")["headline"]!,
        ["description"] = GoodValues("ar")["description"]!,
        ["imageAlt"] = GoodValues("ar")["imageAlt"]!
    };

    [Fact]
    public async Task A_complete_translation_has_no_findings_and_is_checked_in_its_language()
    {
        var result = await CheckAsync(Translated(FullArabic()), "ar");

        Of(result, "translation-complete").ShouldBeEmpty();
        result.Post.Culture.ShouldBe("ar");
        // Measured in Arabic: the Arabic headline, the Arabic description.
        Of(result, "description-length").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_translation_without_its_own_description_or_slug_is_a_warning()
    {
        var arabic = FullArabic();
        arabic.Remove("description");
        var result = await CheckAsync(Translated(arabic, arabicSlug: false), "ar");

        Of(result, "translation-complete").Select(f => f.Where).ShouldBe(
            [new CheckWhereDto(null, "description", "ar"), new CheckWhereDto(null, "slug", "ar")], ignoreOrder: true);
    }

    [Fact]
    public async Task A_translation_needs_no_slug_of_its_own_when_its_kinds_address_has_none()
    {
        var arabic = FullArabic();
        var dated = Translated(arabic, arabicSlug: false) with { UrlPattern = "{urlPrefix}/{year}/{month}/{day}/{publicId}" };

        Of(await CheckAsync(dated, "ar"), "translation-complete").ShouldBeEmpty();
        // A slug pattern still asks for one.
        One(await CheckAsync(dated with { UrlPattern = "{urlPrefix}/{slug}" }, "ar"), "translation-complete").Where.Property.ShouldBe("slug");
    }

    [Fact]
    public async Task A_translation_leaves_out_a_social_text_the_original_has()
    {
        var original = GoodValues().With(("ogTitle", "Line 4 opens today"));
        var result = await CheckAsync(Translated(FullArabic(), original: original), "ar");

        One(result, "translation-complete").Where.Property.ShouldBe("ogTitle");
    }

    [Fact]
    public async Task The_original_language_is_never_held_to_the_translation_rule()
    {
        var arabic = new Dictionary<string, object> { ["headline"] = "عنوان" };

        Of(await CheckAsync(Translated(arabic), "en"), "translation-complete").ShouldBeEmpty();
    }

    // ---- Messages ----

    [Fact]
    public async Task Messages_are_in_arabic_for_an_arabic_caller()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ar-EG");
        try
        {
            var result = await CheckAsync(Post(GoodValues().With(("description", null)), GoodBody()));

            One(result, "description-required").Message.ShouldBe("ليس للمنشور وصف.");
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }
}
