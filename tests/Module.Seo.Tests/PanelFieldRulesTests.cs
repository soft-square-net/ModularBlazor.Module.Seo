using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using soft.square.net.Module.Seo.Panel;

namespace soft.square.net.Module.Seo.Tests;

/// <summary>
/// The panel's search-result and social-card previews read the post's values as its kind's value rules leave them
/// (DynamicFields' docs/field-rules.md), as the page and the checks do: a value its "show when" rule hides is empty,
/// whatever is stored for it, and a calculated value is the computed one. The real panel, rendered against fake answers
/// from Content and DynamicFields; the news kind here has a switch, <c>show</c>, for the conditions to read.
/// </summary>
public class PanelFieldRulesTests
{
    private const string Headline = "Floods close the coast road";
    private const string Description = "The coast road is closed between the two bridges.";

    private const string WhenShown = """{ "visibleWhen": { "match": "All", "tests": [ { "key": "show", "op": "Is", "to": ["true"] } ] } }""";

    private static string Calculated(string formula) => new JsonObject { ["formula"] = formula }.ToJsonString();

    // ---- Description ----

    [Fact]
    public async Task A_description_its_show_when_rule_hides_is_in_no_preview()
    {
        var html = await OpenAsync(Values(show: false), ("description", WhenShown));

        SearchDescription(html).ShouldBe("(no description: search engines pick text from the page)");
        CardDescription(html).ShouldBe("");
    }

    [Fact]
    public async Task A_description_shows_while_its_show_when_rule_holds()
    {
        var html = await OpenAsync(Values(show: true), ("description", WhenShown));

        SearchDescription(html).ShouldBe(Description);
        CardDescription(html).ShouldBe(Description);
    }

    [Fact]
    public async Task A_calculated_description_is_in_the_previews_without_a_stored_value()
    {
        var html = await OpenAsync(Values().With("description", null), ("description", Calculated("concat(headline, \" until Monday\")")));

        SearchDescription(html).ShouldBe("Floods close the coast road until Monday");
        CardDescription(html).ShouldBe("Floods close the coast road until Monday");
    }

    [Fact]
    public async Task A_calculated_description_is_previewed_as_computed_not_as_stored()
    {
        var html = await OpenAsync(Values(), ("description", Calculated("concat(\"By \", author)")));

        SearchDescription(html).ShouldBe("By The newsroom");
        CardDescription(html).ShouldBe("By The newsroom");
    }

    [Fact]
    public async Task A_calculated_description_that_comes_out_empty_is_in_no_preview()
    {
        // Calculated from a value the post does not have, whatever is stored for it.
        var html = await OpenAsync(Values().With("author", null), ("description", Calculated("author")));

        SearchDescription(html).ShouldBe("(no description: search engines pick text from the page)");
        CardDescription(html).ShouldBe("");
    }

    [Fact]
    public async Task A_formula_reads_the_body_of_a_post_that_keeps_it_beside_its_values()
    {
        // As the checks and the page read it: the post's plain body is the root's body when the root has none.
        var post = Post(Values());
        post["body"] = "Crews clear the water.";

        var html = await OpenAsync(post, ("description", Calculated("body")));

        SearchDescription(html).ShouldBe("Crews clear the water.");
    }

    // ---- Title ----

    [Fact]
    public async Task A_headline_its_show_when_rule_hides_is_no_title()
    {
        // Content keeps the post's title in step with the headline: it is not a way round the rule.
        var html = await OpenAsync(Values(show: false), ("headline", WhenShown));

        SearchTitle(html).ShouldBe("(no title)");
        CardTitle(html).ShouldBe("(no title)");
        Placeholder(html, "seoTitle").ShouldBeNullOrEmpty();
    }

    [Fact]
    public async Task A_calculated_headline_is_the_title()
    {
        var html = await OpenAsync(Values(), ("headline", Calculated("concat(author, \" reports floods\")")));

        SearchTitle(html).ShouldBe("The newsroom reports floods");
        CardTitle(html).ShouldBe("The newsroom reports floods");
        Placeholder(html, "seoTitle").ShouldBe("The newsroom reports floods");
    }

    [Fact]
    public async Task A_seo_title_its_show_when_rule_hides_leaves_the_headline_as_the_title()
    {
        var html = await OpenAsync(Values(show: false).With("seoTitle", "Coast road closed"), ("seoTitle", WhenShown));

        SearchTitle(html).ShouldBe(Headline);
        CardTitle(html).ShouldBe(Headline);
    }

    [Fact]
    public async Task A_calculated_seo_title_is_the_title()
    {
        var html = await OpenAsync(Values().With("seoTitle", "Coast road closed"), ("seoTitle", Calculated("upper(headline)")));

        SearchTitle(html).ShouldBe("FLOODS CLOSE THE COAST ROAD");
        CardTitle(html).ShouldBe("FLOODS CLOSE THE COAST ROAD");
    }

    // ---- The social set and the images ----

    [Fact]
    public async Task Social_texts_their_show_when_rules_hide_give_way_to_the_values_they_fall_back_to()
    {
        var html = await OpenAsync(Values(show: false).With("ogTitle", "Share this").With("ogDescription", "Share it now."),
            ("ogTitle", WhenShown), ("ogDescription", WhenShown));

        CardTitle(html).ShouldBe(Headline);
        CardDescription(html).ShouldBe(Description);
    }

    [Fact]
    public async Task Calculated_social_texts_are_the_ones_on_the_card()
    {
        var html = await OpenAsync(Values().With("ogTitle", "Share this"),
            ("ogTitle", Calculated("concat(headline, \" today\")")), ("ogDescription", Calculated("concat(\"By \", author)")));

        CardTitle(html).ShouldBe("Floods close the coast road today");
        CardDescription(html).ShouldBe("By The newsroom");
    }

    [Fact]
    public async Task A_lead_image_its_show_when_rule_hides_is_not_on_the_card()
    {
        var html = await OpenAsync(Values(show: false), ("image", WhenShown));

        CardImage(html).ShouldBeNull();
        html.ShouldContain("No image");
    }

    [Fact]
    public async Task A_lead_image_is_on_the_card_while_its_show_when_rule_holds()
    {
        var html = await OpenAsync(Values(show: true), ("image", WhenShown));

        CardImage(html).ShouldNotBeNull().ShouldContain("/files/lead-1/");
    }

    [Fact]
    public async Task A_social_image_its_show_when_rule_hides_gives_way_to_the_lead_image()
    {
        var html = await OpenAsync(Values(show: false).With("ogImage", "og-1"), ("ogImage", WhenShown));

        CardImage(html).ShouldNotBeNull().ShouldContain("/files/lead-1/");
    }

    // ---- Translations ----

    // Shown only for posts whose headline names floods in Latin letters: the Arabic one does not.
    private const string WhenTheHeadlineSaysFloods =
        """{ "visibleWhen": { "match": "All", "tests": [ { "key": "headline", "op": "Contains", "to": ["Floods"] } ] } }""";

    private static JsonObject Translated(JsonObject values, params (string Key, string Value)[] arabic)
    {
        var post = Post(values);
        var root = new JsonObject();
        foreach (var (key, value) in arabic) root[key] = new JsonObject { ["value"] = value, ["sourceHash"] = "x" };
        post["translations"] = new JsonArray(new JsonObject { ["language"] = "ar", ["nodes"] = new JsonObject { ["$root"] = root } });
        return post;
    }

    [Fact]
    public async Task In_a_translation_the_rules_read_the_translated_values()
    {
        var post = Translated(Values(), ("headline", "الفيضانات تغلق الطريق الساحلي"));

        var arabic = await OpenAsync(post, "ar", ("description", WhenTheHeadlineSaysFloods));
        SearchDescription(arabic).ShouldBe("(no description: search engines pick text from the page)");
        CardDescription(arabic).ShouldBe("");
        // Nor is the original's offered as what readers of this language get.
        Placeholder(arabic, "description").ShouldBeNullOrEmpty();

        var english = await OpenAsync(post, null, ("description", WhenTheHeadlineSaysFloods));
        SearchDescription(english).ShouldBe(Description);
    }

    [Fact]
    public async Task A_calculated_description_is_computed_in_the_language_shown()
    {
        var post = Translated(Values(), ("headline", "الفيضانات تغلق الطريق"), ("description", "وصف مترجم"));

        var html = await OpenAsync(post, "ar", ("description", Calculated("headline")));

        SearchDescription(html).ShouldBe("الفيضانات تغلق الطريق");
    }

    // ---- While the editor types ----

    [Fact]
    public void A_show_when_rule_follows_what_is_being_typed()
    {
        const string whenThereIsASeoTitle = """{ "visibleWhen": { "match": "All", "tests": [ { "key": "seoTitle", "op": "IsSet" } ] } }""";
        var rules = PanelRules.Read(Field(("description", whenThereIsASeoTitle)).ToJsonString());
        var view = PanelPost.From(Post(Values())).In(null)!;
        var form = view.Form();

        new PreviewValues(view, form, rules).Value(SeoKeys.Description).ShouldBeNull();

        form.SetText(SeoKeys.SeoTitle, "Coast road closed");
        new PreviewValues(view, form, rules).Value(SeoKeys.Description).ShouldBe(Description);
    }

    [Fact]
    public void A_formula_follows_what_is_being_typed()
    {
        var rules = PanelRules.Read(Field(("ogDescription", Calculated("description"))).ToJsonString());
        var view = PanelPost.From(Post(Values())).In(null)!;
        var form = view.Form();

        form.SetText(SeoKeys.Description, "Both lanes are under water.");
        new PreviewValues(view, form, rules).Value(SeoKeys.OgDescription).ShouldBe("Both lanes are under water.");
    }

    // ---- The X card ----

    [Theory]
    [InlineData(false, Headline)]
    [InlineData(true, "On X")]
    public void The_x_card_has_its_own_title_only_while_the_rule_shows_it(bool show, string title)
    {
        var rules = PanelRules.Read(Field(("xTitle", WhenShown)).ToJsonString());
        var view = PanelPost.From(Post(Values(show).With("xTitle", "On X"))).In(null)!;

        SocialPreview.X(new PreviewValues(view, view.Form(), rules).Value, PanelLimits.Starter).Title.Full.ShouldBe(title);
    }

    // ---- Without the rules engine ----

    [Fact]
    public void A_module_installed_without_DynamicFields_rendering_reads_no_rules()
    {
        // The module's own assembly, loaded again where the assembly beside it cannot be found.
        var context = new WithoutDynamicFieldsRendering();
        try
        {
            var module = context.LoadFromAssemblyPath(typeof(PanelRules).Assembly.Location);
            var read = module.GetType(typeof(PanelRules).FullName!, throwOnError: true)!.GetMethod(nameof(PanelRules.Read))!;

            read.Invoke(null, [Field(("description", WhenShown)).ToJsonString()]).ShouldBeNull();

            context.Refused.ShouldBeTrue();
        }
        finally
        {
            context.Unload();
        }
    }

    private sealed class WithoutDynamicFieldsRendering() : AssemblyLoadContext(isCollectible: true)
    {
        /// <summary>The assembly was asked for, and refused.</summary>
        public bool Refused { get; private set; }

        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name != "soft.square.net.DynamicFields.Rendering") return null; // everything else: as the tests have it
            Refused = true;
            throw new FileNotFoundException("Not installed.", name.Name);
        }
    }

    // ---- What does not change ----

    [Fact]
    public void A_save_keeps_the_value_a_rule_hides()
    {
        var post = PanelPost.From(Post(Values(show: false)));
        var form = post.In(null)!.Form();
        form.SetText(SeoKeys.SeoTitle, "Coast road closed");

        var saved = post.EditRequest(form)["document"]!["content"]!;

        saved["seoTitle"]!.GetValue<string>().ShouldBe("Coast road closed");
        saved["description"]!.GetValue<string>().ShouldBe(Description);
        saved["image"]!.GetValue<string>().ShouldBe("lead-1");
    }

    [Fact]
    public async Task The_form_keeps_the_stored_value_of_a_hidden_description()
    {
        var html = await OpenAsync(Values(show: false), ("description", WhenShown));

        TextArea(html, "description").ShouldBe(Description);
    }

    [Fact]
    public async Task The_form_keeps_the_stored_value_of_a_calculated_seo_title()
    {
        var html = await OpenAsync(Values().With("seoTitle", "Coast road closed"), ("seoTitle", Calculated("upper(headline)")));

        Input(html, "seoTitle").ShouldBe("Coast road closed");
    }

    [Fact]
    public async Task A_kind_without_rules_is_previewed_as_stored()
    {
        var html = await OpenAsync(Values(show: false).With("ogImage", "og-1"));

        SearchTitle(html).ShouldBe(Headline);
        SearchDescription(html).ShouldBe(Description);
        CardTitle(html).ShouldBe(Headline);
        CardDescription(html).ShouldBe(Description);
        CardImage(html).ShouldNotBeNull().ShouldContain("/files/og-1/");
    }

    [Fact]
    public async Task A_value_without_a_rule_of_its_own_is_previewed_as_stored()
    {
        // Only the lead image has a rule; a value the kind does not define at all (seoTitle) is untouched too.
        var field = Field(("image", WhenShown));
        var properties = field["field"]!["properties"]!.AsArray();
        properties.Remove(properties.First(p => p!["key"]!.GetValue<string>() == "seoTitle"));

        var (html, _) = await RenderAsync(Post(Values(show: false).With("seoTitle", "Coast road closed")), null, field.ToJsonString());

        SearchTitle(html).ShouldBe("Coast road closed");
        SearchDescription(html).ShouldBe(Description);
    }

    [Fact]
    public async Task Without_an_answer_from_DynamicFields_the_previews_show_the_stored_values()
    {
        var (html, _) = await RenderAsync(Post(Values(show: false)), null, field: null);

        SearchTitle(html).ShouldBe(Headline);
        SearchDescription(html).ShouldBe(Description);
        CardImage(html).ShouldNotBeNull().ShouldContain("/files/lead-1/");
    }

    // ---- The post, the kind and the rendering ----

    private static JsonObject Values(bool show = true) => new()
    {
        ["inLanguage"] = "en",
        ["headline"] = Headline,
        ["description"] = Description,
        ["image"] = "lead-1",
        ["author"] = "The newsroom",
        ["show"] = show
    };

    private static JsonObject Post(JsonObject values) => new()
    {
        ["id"] = 42,
        ["postKind"] = "post.news",
        ["title"] = Headline,
        ["body"] = "",
        ["version"] = 3,
        ["document"] = new JsonObject
        {
            ["schemaId"] = "post.news",
            ["schemaVersion"] = 2,
            ["style"] = new JsonObject(),
            ["children"] = new JsonArray(),
            ["content"] = values
        },
        ["translations"] = new JsonArray(),
        ["slugs"] = new JsonObject { ["en"] = "floods" },
        ["urlPrefix"] = "news",
        ["actions"] = new JsonObject { ["editValues"] = true, ["translate"] = true }
    };

    /// <summary>The news kind's version 2 as DynamicFields serves it, with <paramref name="rules"/> on its values.</summary>
    private static JsonObject Field(params (string Key, string Rules)[] rules)
    {
        var properties = new JsonArray();
        void Add(string key, string kind, string? schema = null)
        {
            var property = new JsonObject { ["key"] = key, ["label"] = key, ["kind"] = kind };
            if (schema is not null) property["schemaProperty"] = schema;
            if (rules.FirstOrDefault(r => r.Key == key).Rules is { } own) property["rules"] = JsonNode.Parse(own);
            properties.Add(property);
        }
        Add("headline", "Text", "headline");
        Add("description", "Text", "description");
        Add("image", "Asset", "image");
        Add("author", "Text");
        Add("show", "Boolean");
        Add("body", "RichText", "articleBody");
        Add("seoTitle", "Text");
        Add("ogTitle", "Text");
        Add("ogDescription", "Text");
        Add("ogImage", "Asset");
        Add("xTitle", "Text");
        Add("xDescription", "Text");
        Add("xImage", "Asset");
        return new JsonObject
        {
            ["field"] = new JsonObject
            {
                ["key"] = "post.news", ["version"] = 2, ["title"] = "News", ["schemaType"] = "NewsArticle", ["properties"] = properties
            }
        };
    }

    private static Task<string> OpenAsync(JsonObject valuesOrPost, params (string Key, string Rules)[] rules) =>
        OpenAsync(valuesOrPost.ContainsKey("document") ? valuesOrPost : Post(valuesOrPost), null, rules);

    private static async Task<string> OpenAsync(JsonObject post, string? culture, params (string Key, string Rules)[] rules) =>
        (await RenderAsync(post, culture, Field(rules).ToJsonString())).Html;

    private static Task<(string Html, List<string> Calls)> RenderAsync(JsonObject post, string? culture, string? field)
    {
        var answers = new Dictionary<string, string>
        {
            ["api/storage/items/lead-1/image"] = ImageInfo("lead-1"),
            ["api/storage/items/og-1/image"] = ImageInfo("og-1")
        };
        if (field is not null) answers["api/dynamicfields/fields/post.news/versions/2"] = field;
        return PanelRenderTests.RenderAsync(culture, arabic: false, goTo: false, post: post.ToJsonString(), extra: answers);
    }

    private static string ImageInfo(string id) => JsonSerializer.Serialize(new
    {
        path = $"/api/storage/public/files/{id}",
        slug = id,
        version = "v1",
        formats = new[] { "webp" },
        crops = new[] { new { name = "1.91:1", ratio = 1.91, sizes = new[] { new { width = 800, height = 419 } } } }
    });

    // ---- What the panel shows ----

    private static string SearchTitle(string html) => Div(html, "seo-serp-title");
    private static string SearchDescription(string html) => Div(html, "seo-serp-description");
    private static string CardTitle(string html) => Div(html, "seo-card-title");
    private static string CardDescription(string html) => Div(html, "seo-card-description");

    private static string Div(string html, string css)
    {
        var found = Regex.Match(html, $"<div class=\"{css}\">(.*?)</div>", RegexOptions.Singleline);
        found.Success.ShouldBeTrue($"No {css} in:\n{html}");
        return found.Groups[1].Value;
    }

    /// <summary>The address of the social card's image, or null when the card shows none.</summary>
    private static string? CardImage(string html) =>
        Regex.Match(html, "<img class=\"seo-card-image\" src=\"([^\"]*)\"") is { Success: true } found ? found.Groups[1].Value : null;

    private static string Tag(string html, string element, string key)
    {
        var found = Regex.Match(html, $"<{element}[^>]*\\bid=\"seo-panel-{key}\"[^>]*>");
        found.Success.ShouldBeTrue($"No {element} for {key} in:\n{html}");
        return found.Value;
    }

    private static string? Attribute(string tag, string name) =>
        Regex.Match(tag, $"\\s{name}=\"([^\"]*)\"") is { Success: true } found ? found.Groups[1].Value : null;

    private static string? Placeholder(string html, string key) =>
        Attribute(Tag(html, key == "description" ? "textarea" : "input", key), "placeholder");

    private static string? Input(string html, string key) => Attribute(Tag(html, "input", key), "value");

    private static string TextArea(string html, string key)
    {
        var found = Regex.Match(html, $"<textarea[^>]*\\bid=\"seo-panel-{key}\"[^>]*>(.*?)</textarea>", RegexOptions.Singleline);
        found.Success.ShouldBeTrue($"No textarea for {key} in:\n{html}");
        return found.Groups[1].Value;
    }
}

file static class JsonValues
{
    /// <summary>The values with one changed (null: taken out).</summary>
    public static JsonObject With(this JsonObject values, string key, string? value)
    {
        if (value is null) values.Remove(key);
        else values[key] = value;
        return values;
    }
}
