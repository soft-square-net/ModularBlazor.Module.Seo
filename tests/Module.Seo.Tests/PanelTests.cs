using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.Seo.Panel;
using soft.square.net.WebApi.Modules.Seo.Client;
using ClientMeasure = soft.square.net.Module.Seo.Measuring.TextMeasure;
using ServerMeasure = soft.square.net.WebApi.Modules.Seo.Core.Checks.TextMeasure;

namespace soft.square.net.Module.Seo.Tests;

/// <summary>
/// The SEO panel's logic, without a browser: measuring in pixels as the rules do, cutting the previews, the social cards'
/// fallbacks, reading a post and the requests it saves with, and turning check results into the panel's list.
/// </summary>
public class PanelTests
{
    private const string English = "Floods close the coast road as the storm moves north overnight";
    private const string Arabic = "الأمطار الغزيرة تغلق الطريق الساحلي مع تحرك العاصفة شمالاً خلال الليل";

    // ---- Pixel measurement ----

    [Theory]
    [InlineData(English)]
    [InlineData(Arabic)]
    [InlineData("مُحَمَّد and Café — 2026 🚀")]
    [InlineData("")]
    public void The_panel_measures_exactly_as_the_rules_do(string text)
    {
        ClientMeasure.TitlePixels(text).ShouldBe(ServerMeasure.TitlePixels(text));
        ClientMeasure.DescriptionPixels(text).ShouldBe(ServerMeasure.DescriptionPixels(text));
        ClientMeasure.Characters(text).ShouldBe(ServerMeasure.Characters(text));
    }

    [Fact]
    public void The_title_preview_measures_at_20_px_and_the_description_at_13_px()
    {
        SearchPreview.Title(English, 580).Size.ShouldBe(ServerMeasure.Pixels(English, 20));
        SearchPreview.Description(English, 920).Size.ShouldBe(ServerMeasure.Pixels(English, 13));
    }

    // ---- Preview truncation ----

    [Fact]
    public void A_title_that_fits_is_shown_whole()
    {
        var title = SearchPreview.Title("Storm closes coast road", 580);

        title.Truncated.ShouldBeFalse();
        title.Over.ShouldBeFalse();
        title.Shown.ShouldBe("Storm closes coast road");
    }

    [Theory]
    [InlineData(English)]
    [InlineData(Arabic)]
    public void A_title_too_wide_is_cut_after_a_whole_word_and_fits_the_limit(string text)
    {
        const int limit = 300;
        var title = SearchPreview.Title(text, limit);

        title.Over.ShouldBeTrue();
        title.Truncated.ShouldBeTrue();
        title.Shown.ShouldEndWith(" " + SearchPreview.Ellipsis);
        ServerMeasure.TitlePixels(title.Shown).ShouldBeLessThanOrEqualTo(limit);
        var kept = title.Shown[..^2];
        text.ShouldStartWith(kept);
        text[kept.Length].ShouldBe(' '); // cut between words
        // One more word would not have fitted.
        var next = text.IndexOf(' ', kept.Length + 1) is var i and > 0 ? text[..i] : text;
        ServerMeasure.TitlePixels(next + " " + SearchPreview.Ellipsis).ShouldBeGreaterThan(limit);
    }

    [Fact]
    public void A_single_word_too_wide_is_cut_between_letters_keeping_their_marks()
    {
        const string word = "مُحَمَّدٌمُحَمَّدٌمُحَمَّدٌمُحَمَّدٌ";
        var title = SearchPreview.Title(word, 60);

        title.Shown.ShouldEndWith(SearchPreview.Ellipsis);
        title.Shown.Length.ShouldBeGreaterThan(1);
        ServerMeasure.TitlePixels(title.Shown).ShouldBeLessThanOrEqualTo(60);
        var kept = title.Shown[..^1];
        word.ShouldStartWith(kept);
        // The cut falls between two letters with their marks, never between a letter and its mark.
        System.Globalization.StringInfo.ParseCombiningCharacters(word).ShouldContain(kept.Length);
    }

    [Fact]
    public void The_description_is_cut_at_its_pixel_limit_with_spaces_folded()
    {
        var text = string.Join("\n  ", Enumerable.Repeat("The storm closed roads across the region.", 8));
        var description = SearchPreview.Description(text, 920);

        description.Full.ShouldNotContain("\n");
        description.Full.ShouldNotContain("  ");
        description.Truncated.ShouldBeTrue();
        ServerMeasure.DescriptionPixels(description.Shown).ShouldBeLessThanOrEqualTo(920);
        description.Share.ShouldBe(1.0);
    }

    [Fact]
    public void An_empty_text_is_empty_and_not_over()
    {
        var title = SearchPreview.Title("  ", 580);

        title.IsEmpty.ShouldBeTrue();
        title.Over.ShouldBeFalse();
        title.Share.ShouldBe(0);
    }

    [Fact]
    public void Social_texts_are_cut_by_characters_as_readers_count_them()
    {
        // Each letter with its marks is one character.
        var text = string.Concat(Enumerable.Repeat("مُ", 10)) + " " + string.Concat(Enumerable.Repeat("حَ", 10));
        var fitted = SocialPreview.Fit(text, 15);

        fitted.Size.ShouldBe(21);
        fitted.Over.ShouldBeTrue();
        fitted.Shown.ShouldBe(string.Concat(Enumerable.Repeat("مُ", 10)) + " " + SearchPreview.Ellipsis);
        ClientMeasure.Characters(fitted.Shown).ShouldBeLessThanOrEqualTo(15);
    }

    // ---- Social cards ----

    private static Func<string, string?> Values(params (string Key, string? Value)[] values) =>
        key => values.FirstOrDefault(v => v.Key == key).Value;

    [Fact]
    public void The_open_graph_card_falls_back_to_the_seo_title_then_the_headline_and_to_the_lead_image()
    {
        var limits = PanelLimits.Starter;

        var withSeoTitle = SocialPreview.OpenGraph(Values((SeoKeys.Headline, "Headline"), (SeoKeys.SeoTitle, "SEO title"),
            (SeoKeys.Description, "Description"), (SeoKeys.LeadImage, "lead")), limits);
        withSeoTitle.Title.Full.ShouldBe("SEO title");
        withSeoTitle.TitleFrom.ShouldBe(SeoKeys.SeoTitle);
        withSeoTitle.Description.Full.ShouldBe("Description");
        withSeoTitle.ImageId.ShouldBe("lead");
        withSeoTitle.ImageFrom.ShouldBe(SeoKeys.LeadImage);

        var headlineOnly = SocialPreview.OpenGraph(Values((SeoKeys.Headline, "Headline")), limits);
        headlineOnly.Title.Full.ShouldBe("Headline");
        headlineOnly.Description.IsEmpty.ShouldBeTrue();
        headlineOnly.ImageId.ShouldBeNull();

        var own = SocialPreview.OpenGraph(Values((SeoKeys.Headline, "Headline"), (SeoKeys.OgTitle, "OG"), (SeoKeys.OgImage, "og")), limits);
        own.Title.Full.ShouldBe("OG");
        own.ImageFrom.ShouldBe(SeoKeys.OgImage);
    }

    [Fact]
    public void The_x_card_falls_back_to_the_open_graph_card_value_by_value()
    {
        var limits = PanelLimits.Starter with { XTitleChars = 10 };
        var x = SocialPreview.X(Values((SeoKeys.Headline, "Headline"), (SeoKeys.OgTitle, "Open Graph title"),
            (SeoKeys.XDescription, "X only"), (SeoKeys.OgImage, "og")), limits);

        x.Title.Full.ShouldBe("Open Graph title");
        x.TitleFrom.ShouldBe(SeoKeys.OgTitle);
        x.Title.Limit.ShouldBe(10);
        x.Title.Shown.ShouldBe("Open " + SearchPreview.Ellipsis);
        x.Description.Full.ShouldBe("X only");
        x.DescriptionFrom.ShouldBe(SeoKeys.XDescription);
        x.ImageId.ShouldBe("og");
    }

    // ---- Limits ----

    [Fact]
    public void Limits_come_from_the_resolved_policy_and_fall_back_to_the_starter_ones()
    {
        var policy = new ResolvedPolicyDto
        {
            Rules =
            [
                new ResolvedRule { Rule = "title-width", Limits = new Dictionary<string, int> { ["maxPixels"] = 600 } },
                new ResolvedRule { Rule = "x-set", Limits = new Dictionary<string, int> { ["maxTitleChars"] = 55 } }
            ]
        };

        var limits = PanelLimits.From(policy, "en");
        limits.TitlePixels.ShouldBe(600);
        limits.XTitleChars.ShouldBe(55);
        limits.DescriptionPixels.ShouldBe(920);
        limits.DescriptionMaxChars.ShouldBe(160);

        PanelLimits.From(null, "ar-EG").DescriptionMaxChars.ShouldBe(200);
        PanelLimits.From(null, "ar").DescriptionMinChars.ShouldBe(60);
    }

    // ---- Result mapping ----

    private static CheckResultDto Result(params CheckFindingDto[] findings) => new()
    {
        PolicyVersion = 4,
        Post = new CheckedPostDto { Id = "42", Version = 3, Culture = "ar", Kind = "post.news" },
        Passed = !findings.Any(f => f.Level == SeoLevel.Blocks),
        Findings = findings,
        NotChecked = ["internal-link"],
        CheckedAt = DateTimeOffset.Parse("2026-12-02T09:00:00Z")
    };

    private static CheckFindingDto Finding(string rule, SeoLevel level, string? property, string? content = null, CheckMeasureDto? measure = null) => new()
    {
        Rule = rule,
        Level = level,
        Message = rule + " message",
        Fix = "",
        Where = new CheckWhereDto { Property = property, Content = content, Culture = "ar" },
        Measure = measure
    };

    [Fact]
    public void Results_list_blocks_first_then_in_the_order_the_api_sent()
    {
        var summary = CheckSummary.From(Result(
            Finding("title-width", SeoLevel.Warning, "seoTitle", measure: new CheckMeasureDto { Value = 640, Limit = 580, Unit = "pixels" }),
            Finding("image-alt", SeoLevel.Blocks, "imageAlt", "node-7"),
            Finding("og-set", SeoLevel.Warning, "ogTitle"),
            Finding("headline-required", SeoLevel.Blocks, "headline")));

        summary.Findings.Select(f => f.Rule).ShouldBe(["image-alt", "headline-required", "title-width", "og-set"]);
        summary.Blocking.ShouldBe(2);
        summary.Warnings.ShouldBe(2);
        summary.Passed.ShouldBeFalse();
        summary.PolicyVersion.ShouldBe(4);
        summary.CheckedVersion.ShouldBe(3);
        summary.Culture.ShouldBe("ar");
        summary.NotChecked.ShouldBe(["internal-link"]);
    }

    [Fact]
    public void A_result_keeps_its_place_measure_and_level_and_drops_an_empty_fix()
    {
        var summary = CheckSummary.From(Result(
            Finding("image-alt", SeoLevel.Blocks, "imageAlt", "node-7"),
            Finding("title-width", SeoLevel.Warning, "seoTitle", measure: new CheckMeasureDto { Value = 640, Limit = 580, Unit = "pixels" }),
            Finding("heading-structure", SeoLevel.Warning, null)));

        var block = summary.Findings[0];
        block.Location.ShouldBe(new SeoLocation("imageAlt", "node-7"));
        block.Location!.IsInPanel.ShouldBeFalse();
        block.Blocks.ShouldBeTrue();
        block.LevelClass.ShouldBe("seo-level-blocks");
        block.LevelText.ShouldBe("Blocks publishing");
        block.PlaceLabel.ShouldBe("the block");
        block.Fix.ShouldBeNull();

        var title = summary.Findings[1];
        title.Location!.IsInPanel.ShouldBeTrue();
        title.PlaceLabel.ShouldBe("SEO title");
        title.Measure!.Value.ShouldBe(640);
        title.LevelClass.ShouldBe("seo-level-warning");

        summary.Findings[2].Location.ShouldBeNull(); // the page as a whole: no "go to"
        summary.Findings[2].PlaceLabel.ShouldBeNull();

        summary.About(SeoKeys.SeoTitle).Single().Rule.ShouldBe("title-width");
        summary.About("imageAlt").ShouldBeEmpty(); // in a block, not the post's own value
    }

    [Theory]
    [InlineData("headline", null, "headline")]
    [InlineData("imageAlt", "node-7", "node-7/imageAlt")]
    public void A_location_goes_to_the_host_as_text_and_back(string property, string? content, string text)
    {
        var location = new SeoLocation(property, content);

        location.ToString().ShouldBe(text);
        SeoLocation.Parse(text).ShouldBe(location);
        SeoLocation.Parse("").ShouldBeNull();
    }

    // ---- Reading a post and saving its values ----

    private static PanelPost Post() => PanelPost.Parse("""
        {
          "id": 42, "postKind": "post.news", "title": "Floods", "body": "", "version": 3,
          "document": {
            "schemaId": "post.news", "schemaVersion": 2, "style": {}, "children": [],
            "content": { "headline": "Floods close the road", "inLanguage": "en", "description": "Roads closed.",
                         "seoTitle": "Floods: coast road closed", "ogImage": { "id": "img-1" }, "image": "lead-1",
                         "noindex": false, "canonical": "https://example.com/a" }
          },
          "translations": [
            { "language": "ar", "nodes": { "$root": { "headline": { "value": "فيضانات", "sourceHash": "x" },
                                                       "seoTitle": { "value": "فيضانات تغلق الطريق", "sourceHash": "y" } },
                                            "node-7": { "text": { "value": "نص", "sourceHash": "z" } } } }
          ],
          "slugs": { "en": "floods", "ar": "فيضانات" },
          "urlPrefix": "news",
          "actions": { "editValues": true, "translate": true }
        }
        """);

    [Fact]
    public void A_post_is_read_in_its_languages_with_the_translation_laid_over()
    {
        var post = Post();
        post.Languages.ShouldBe(["en", "ar"]);
        post.CanEditValues.ShouldBeTrue();

        var en = post.In(null)!;
        en.IsOriginal.ShouldBeTrue();
        en.Headline.ShouldBe("Floods close the road");
        en.Slug.ShouldBe("floods");

        var ar = post.In("ar-EG")!; // a regional language takes its parent's translation
        ar.IsOriginal.ShouldBeFalse();
        ar.TranslationLanguage.ShouldBe("ar");
        ar.Headline.ShouldBe("فيضانات");
        ar.Text(SeoKeys.Description).ShouldBe("Roads closed."); // not translated: the original's
        ar.InheritedText(SeoKeys.Description).ShouldBe("Roads closed.");

        post.In("fr").ShouldBeNull(); // no translation, no page
    }

    [Theory]
    [InlineData("\"language\": \"ar\",", "ar")] // Content says: the tenant's default language
    [InlineData("", "en")] // a Content that does not say
    public void A_post_that_names_no_language_is_in_the_one_Content_says(string says, string expected)
    {
        var post = PanelPost.Parse($$"""
            { "id": 7, "postKind": "post.story", "title": "المكتبة", "version": 1, {{says}} "translations": [], "slugs": {},
              "document": { "schemaId": "post.story", "schemaVersion": 1, "content": { "headline": "المكتبة" }, "style": {}, "children": [] } }
            """);

        post.Languages.ShouldBe([expected]);
        post.In(expected)!.IsOriginal.ShouldBeTrue();
        post.In(expected)!.Headline.ShouldBe("المكتبة");
        post.In(expected == "ar" ? "en" : "ar").ShouldBeNull();
    }

    [Fact]
    public void The_form_holds_the_language_s_own_values()
    {
        var en = Post().In("en")!.Form();
        en.Text(SeoKeys.SeoTitle).ShouldBe("Floods: coast road closed");
        en.Image(SeoKeys.OgImage).ShouldBe("img-1");
        en.Canonical.ShouldBe("https://example.com/a");
        en.IsDirty.ShouldBeFalse();

        var ar = Post().In("ar")!.Form();
        ar.Text(SeoKeys.SeoTitle).ShouldBe("فيضانات تغلق الطريق");
        ar.Text(SeoKeys.Description).ShouldBeNull(); // its own translation gives none
    }

    [Fact]
    public void Saving_the_original_sends_the_document_with_only_the_changed_values()
    {
        var post = Post();
        var form = post.In("en")!.Form();
        form.SetText(SeoKeys.Description, "  Roads along the coast are closed.  ");
        form.SetText(SeoKeys.SeoTitle, "");
        form.Noindex = true;
        form.IsDirty.ShouldBeTrue();

        var request = post.EditRequest(form);

        request["version"]!.GetValue<int>().ShouldBe(3);
        request["title"]!.GetValue<string>().ShouldBe("Floods");
        var root = request["document"]!["content"]!.AsObject();
        root["description"]!.GetValue<string>().ShouldBe("Roads along the coast are closed.");
        root.ContainsKey("seoTitle").ShouldBeFalse(); // emptied: the headline again
        root["noindex"]!.GetValue<bool>().ShouldBeTrue();
        root["ogImage"]!["id"]!.GetValue<string>().ShouldBe("img-1"); // unchanged keeps its shape
        root["headline"]!.GetValue<string>().ShouldBe("Floods close the road");
        request["document"]!["schemaId"]!.GetValue<string>().ShouldBe("post.news");
        post.Root["description"]!.GetValue<string>().ShouldBe("Roads closed."); // the post read is left as it was
    }

    [Fact]
    public void Saving_a_translation_keeps_its_other_values_and_hashes_the_source_as_dynamicfields_does()
    {
        var post = Post();
        var form = post.In("ar")!.Form();
        form.SetText(SeoKeys.Description, "طرق مغلقة على الساحل");
        form.SetText(SeoKeys.SeoTitle, " ");

        var request = post.TranslationRequest("ar", form);

        request["version"]!.GetValue<int>().ShouldBe(3);
        var nodes = request["nodes"]!.AsObject();
        nodes["node-7"]!["text"]!["value"]!.GetValue<string>().ShouldBe("نص");
        var root = nodes["$root"]!.AsObject();
        root["headline"]!["value"]!.GetValue<string>().ShouldBe("فيضانات");
        root.ContainsKey("seoTitle").ShouldBeFalse(); // emptied: readers get the original's
        root["description"]!["value"]!.GetValue<string>().ShouldBe("طرق مغلقة على الساحل");
        root["description"]!["sourceHash"]!.GetValue<string>().ShouldBe(DynamicFieldsHash("s:Roads closed."));
    }

    [Fact]
    public void The_source_hash_matches_dynamicfields_for_texts_other_values_and_none()
    {
        PanelPost.SourceHash(JsonValue.Create("Roads closed.")).ShouldBe(DynamicFieldsHash("s:Roads closed."));
        PanelPost.SourceHash(null).ShouldBe(DynamicFieldsHash("s:"));
        PanelPost.SourceHash(new JsonArray("a", "b")).ShouldBe(DynamicFieldsHash("j:" + JsonSerializer.Serialize(JsonDocument.Parse("""["a","b"]""").RootElement)));
    }

    /// <summary>DynamicFields' <c>ContentTranslator.SourceHash</c>, written out.</summary>
    private static string DynamicFieldsHash(string canonical) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..16];

    [Fact]
    public void Reverting_the_form_brings_back_what_was_saved()
    {
        var form = Post().In("en")!.Form();
        form.SetText(SeoKeys.OgTitle, "New");
        form.SetImage(SeoKeys.XImage, "img-2");
        form.Noindex = true;

        form.Revert();

        form.IsDirty.ShouldBeFalse();
        form.Noindex.ShouldBeFalse();
        form.Image(SeoKeys.XImage).ShouldBeNull();
    }

    // ---- Hosting ----

    [Theory]
    [InlineData("contents/posts/42", "42")]
    [InlineData("contents/posts/42/?tab=seo", "42")]
    [InlineData("contents/posts/new", null)]
    [InlineData("contentdesigner/studio/42", null)]
    public void The_context_panel_reads_the_post_from_content_s_route(string relative, string? expected) =>
        SeoPostPanel.PostFromRoute(relative).ShouldBe(expected);

    [Fact]
    public void The_studio_finds_the_panel_in_its_designer_dock_by_the_local_id_seo()
    {
        var dock = typeof(SeoPanel).Assembly.GetCustomAttributes(typeof(DockPanelAttribute), false).Cast<DockPanelAttribute>().Single();

        dock.Id.ShouldBe("seo");
        dock.ForStudio.ShouldBe("contentdesigner.designer");
        dock.ForContext.ShouldBe(["content.post"]);
        dock.Component.ShouldBe(typeof(SeoPostPanel));
    }

    [Fact]
    public void Go_to_reaches_the_host_as_the_studio_s_json_with_a_number_per_request()
    {
        JsonNode.Parse(SeoPanelContext.GoToValue("12", new SeoLocation("imageAlt", "node-7"), 3))!.ToJsonString()
            .ShouldBe("""{"postId":12,"content":"node-7","property":"headline","n":3}""".Replace("headline", "imageAlt"));
        JsonNode.Parse(SeoPanelContext.GoToValue("12", new SeoLocation("headline"), 4))!.ToJsonString()
            .ShouldBe("""{"postId":12,"property":"headline","n":4}""");
    }

    [Fact]
    public void The_preview_image_is_the_social_card_rendition_about_600_px_wide()
    {
        var info = JsonDocument.Parse("""
            { "path": "/api/storage/public/files/abc", "slug": "storm", "version": "v3", "formats": ["webp", "jpg"],
              "crops": [ { "name": "original", "ratio": 1.5, "sizes": [ { "width": 1200, "height": 800 } ] },
                         { "name": "1.91:1", "ratio": 1.91, "sizes": [ { "width": 400, "height": 209 }, { "width": 800, "height": 419 }, { "width": 1200, "height": 628 } ] } ] }
            """).RootElement;

        SocialImages.RenditionUrl(info, new Uri("https://gateway.example/"))
            .ShouldBe("https://gateway.example/api/storage/public/files/abc/800x419/storm.webp?v=v3");

        SocialImages.RenditionUrl(JsonDocument.Parse("""{ "path": null, "crops": [] }""").RootElement, null).ShouldBeNull();
    }

    [Fact]
    public void The_panel_s_contract_uses_only_types_a_host_without_a_reference_can_pass()
    {
        var parameters = typeof(SeoPanel).GetProperties()
            .Where(p => p.GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.ParameterAttribute), false).Length > 0)
            .ToDictionary(p => p.Name, p => p.PropertyType);

        parameters.Keys.ShouldBe(["PostId", "Version", "Culture", "GoTo", "Saved", "HostHasChanges", "ReadOnly", "CheckRequest", "HostReloadsOnSave", "Displays"],
            ignoreOrder: true);
        parameters.Values.ShouldAllBe(t => t.Assembly == typeof(object).Assembly || t.Namespace!.StartsWith("Microsoft.AspNetCore.Components"));
        parameters["GoTo"].ShouldBe(typeof(Microsoft.AspNetCore.Components.EventCallback<string>));
        parameters["Saved"].ShouldBe(typeof(Microsoft.AspNetCore.Components.EventCallback<int>));
    }
}
