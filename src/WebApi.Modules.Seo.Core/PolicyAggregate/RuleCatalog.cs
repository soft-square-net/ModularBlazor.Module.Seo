namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>A rule that exists: what it checks, its starter level and the limits it takes.</summary>
/// <param name="Key">Lower-case words joined by <c>-</c>; a module's own rules start with its id (<c>ai.readability</c>).</param>
/// <param name="Group">Where the policy page lists it (<see cref="RuleGroups"/>).</param>
/// <param name="Title">A short name, in English (the client translates it).</param>
/// <param name="Description">What it finds, in English.</param>
/// <param name="StarterLevel">Its level in the starter policy, and for a policy saved before the rule existed.</param>
/// <param name="Limits">The limits it takes, with their starter values.</param>
/// <param name="Reads">The post values it reads (<c>image</c>, <c>imageAlt</c>), so the panel can point at them.</param>
public sealed record RuleDefinition(
    string Key,
    string Group,
    string Title,
    string Description,
    SeoLevel StarterLevel,
    IReadOnlyList<LimitDefinition> Limits,
    IReadOnlyList<string> Reads)
{
    public LimitDefinition? Limit(string key) => Limits.FirstOrDefault(l => l.Key == key);
}

/// <summary>One limit of a rule: a whole number in a unit.</summary>
/// <param name="Key">Its name in the policy (<c>maxChars</c>).</param>
/// <param name="Title">A short name, in English.</param>
/// <param name="Unit">characters, pixels, words, links or times (<see cref="LimitUnits"/>).</param>
/// <param name="Starter">Its value in the starter policy.</param>
public sealed record LimitDefinition(string Key, string Title, string Unit, int Starter);

public static class RuleGroups
{
    public const string Images = "images";
    public const string Title = "title";
    public const string Description = "description";
    public const string Social = "social";
    public const string Body = "body";
    public const string Links = "links";
    public const string Address = "address";
    public const string Translations = "translations";
    public const string Trust = "trust";
    public const string Page = "page";

    /// <summary>The order the policy page shows them in; rules of other modules come last, in their own group.</summary>
    public static IReadOnlyList<string> All { get; } = [Images, Title, Description, Social, Body, Links, Address, Translations, Trust, Page];
}

public static class LimitUnits
{
    public const string Characters = "characters";
    public const string Pixels = "pixels";
    public const string Words = "words";
    public const string Links = "links";
    public const string Times = "times";
}

/// <summary>
/// The built-in page rules (page-rules.md, design.md "Built-in rules"), with the starter policy's levels and limits.
/// The checks that measure them are in UseCases/Checks (wave 3a); a rule without one is reported as not checked yet. Rules of other modules are added the same way
/// later (an assembly attribute, design.md "Rules from other modules"); a policy may already name them, and they are
/// shown as unavailable until their module is installed.
/// </summary>
public static class RuleCatalog
{
    /// <summary>
    /// Starter limits per language (page-rules.md, "Starter policy"; wave 3a). Arabic is drawn about a fifth narrower than
    /// English at the same font (0.35 em a character against 0.44, Arial): 160 English characters fill Google's 920 px,
    /// 200 Arabic ones do. So the description's character limits are wider in Arabic, and its pixel limit stays the same.
    /// Titles are measured in pixels only, Arabic with its own joined letter widths (TextMeasure), so they need no override.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>> StarterLanguageLimits { get; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>>
        {
            ["description-length"] = new Dictionary<string, IReadOnlyDictionary<string, int>>
            {
                ["ar"] = new Dictionary<string, int> { ["minChars"] = 60, ["maxChars"] = 200 }
            }
        };

    /// <summary>The post kinds' starter minimum length (page-rules.md, "Body"): every other kind takes the rule's own.</summary>
    public static IReadOnlyDictionary<string, int> StarterMinimumWords { get; } = new Dictionary<string, int>
    {
        ["post.news"] = 150,
        ["post.article"] = 300,
        ["post.review"] = 400,
        ["post.photo-story"] = 0,
        ["post.video"] = 0,
        ["post.story"] = 0
    };

    private static RuleDefinition Rule(string key, string group, string title, string description, SeoLevel level,
        LimitDefinition[]? limits = null, string[]? reads = null) =>
        new(key, group, title, description, level, limits ?? [], reads ?? []);

    private static LimitDefinition Limit(string key, string title, string unit, int starter) => new(key, title, unit, starter);

    public static IReadOnlyList<RuleDefinition> BuiltIn { get; } =
    [
        // Images
        Rule("lead-image-alt", RuleGroups.Images, "Lead image without alternative text",
            "The post's lead image has no alternative text: its imageAlt value is empty (the headline never stands in for it).",
            SeoLevel.Blocks, reads: ["image", "imageAlt"]),
        Rule("image-alt", RuleGroups.Images, "Image without alternative text",
            "An image in the body, or in a block, has no alternative text.", SeoLevel.Blocks),
        Rule("image-alt-quality", RuleGroups.Images, "Weak alternative text",
            "Alternative text that is the file name, is longer than the limit, starts with \"image of\" / \"صورة\", or repeats the caption word for word.",
            SeoLevel.Warning, [Limit("maxChars", "Longest", LimitUnits.Characters, 125)], ["imageAlt"]),
        Rule("lead-image-min-width", RuleGroups.Images, "Lead image too small for Google",
            "The lead image is narrower than Google's minimum for article images.", SeoLevel.Blocks,
            [Limit("minWidth", "Narrowest", LimitUnits.Pixels, 696)], ["image"]),
        Rule("lead-image-width", RuleGroups.Images, "Lead image too small for large previews",
            "The lead image is narrower than large previews (Discover, social cards) need.", SeoLevel.Warning,
            [Limit("minWidth", "Narrowest", LimitUnits.Pixels, 1200)], ["image"]),
        Rule("lead-image-required", RuleGroups.Images, "No lead image",
            "The post kind has a lead image and this post has none: search results, Discover and social cards show it.",
            SeoLevel.Warning, reads: ["image"]),

        // Title
        Rule("headline-required", RuleGroups.Title, "No headline", "The post has no headline.", SeoLevel.Blocks, reads: ["headline"]),
        Rule("title-width", RuleGroups.Title, "Title too wide",
            "The page title (the SEO title, else the headline) is wider than a search result shows, measured at Google's result font.",
            SeoLevel.Warning, [Limit("maxPixels", "Widest", LimitUnits.Pixels, 580)], ["seoTitle", "headline"]),
        Rule("news-headline-length", RuleGroups.Title, "Headline too long for Google News",
            "The headline is longer than Google News shows.", SeoLevel.Warning,
            [Limit("maxChars", "Longest", LimitUnits.Characters, 110)], ["headline"]),
        Rule("duplicate-title", RuleGroups.Title, "Duplicate title",
            "Another published post has the same title.", SeoLevel.Warning, reads: ["seoTitle", "headline"]),
        Rule("about-in-title", RuleGroups.Title, "Subject not up front",
            "The post's about concept isn't in the first half of the title.", SeoLevel.Warning, reads: ["seoTitle", "headline", "about"]),
        Rule("title-style", RuleGroups.Title, "Title style",
            "The title is in ALL CAPS, has more than one \"!\" or \"?\", or differs from the headline only by clickbait words.",
            SeoLevel.Warning, reads: ["seoTitle", "headline"]),
        Rule("keywords-in-title", RuleGroups.Title, "Keywords missing from title and description",
            "None of the post's keywords is in the headline or the description.", SeoLevel.Warning,
            reads: ["headline", "description", "keywords"]),

        // Description
        Rule("description-required", RuleGroups.Description, "No description",
            "The post has no meta description.", SeoLevel.Blocks, reads: ["description"]),
        Rule("description-length", RuleGroups.Description, "Description length",
            "The description is shorter or longer than search results show well.", SeoLevel.Warning,
            [
                Limit("minChars", "Shortest", LimitUnits.Characters, 50),
                Limit("maxChars", "Longest", LimitUnits.Characters, 160),
                Limit("maxPixels", "Widest", LimitUnits.Pixels, 920)
            ], ["description"]),
        Rule("duplicate-description", RuleGroups.Description, "Duplicate description",
            "Another published post has the same description.", SeoLevel.Warning, reads: ["description"]),

        // Social cards (the two optional sets, each falling back to the SEO values)
        Rule("og-set", RuleGroups.Social, "Open Graph card",
            "The card Facebook, LinkedIn, WhatsApp and Telegram show (ogTitle, ogDescription, ogImage, else the SEO title, description and lead image) has no image, an image narrower than the limit, or a title or description longer than the limit.",
            SeoLevel.Warning,
            [
                Limit("maxTitleChars", "Longest title", LimitUnits.Characters, 90),
                Limit("maxDescriptionChars", "Longest description", LimitUnits.Characters, 200),
                Limit("minImageWidth", "Narrowest image", LimitUnits.Pixels, 1200)
            ], ["ogTitle", "ogDescription", "ogImage", "seoTitle", "headline", "description", "image"]),
        Rule("x-set", RuleGroups.Social, "X card",
            "The card X shows (xTitle, xDescription, xImage, else the Open Graph card) has no image, an image narrower than the limit, or a title or description longer than the limit.",
            SeoLevel.Warning,
            [
                Limit("maxTitleChars", "Longest title", LimitUnits.Characters, 70),
                Limit("maxDescriptionChars", "Longest description", LimitUnits.Characters, 200),
                Limit("minImageWidth", "Narrowest image", LimitUnits.Pixels, 600)
            ], ["xTitle", "xDescription", "xImage", "ogTitle", "ogDescription", "ogImage"]),

        // Body
        Rule("body-min-words", RuleGroups.Body, "Thin content",
            "The body has fewer words than the post kind's minimum (Arabic words are split on spaces only).", SeoLevel.Warning,
            [Limit("words", "Fewest", LimitUnits.Words, 300)], ["body"]),
        Rule("subheading-gap", RuleGroups.Body, "Long stretch without a subheading",
            "More words than the limit pass without a section or a heading.", SeoLevel.Warning,
            [Limit("words", "Most words", LimitUnits.Words, 300)], ["body"]),
        Rule("paragraph-length", RuleGroups.Body, "Long paragraph",
            "A paragraph runs over the limit.", SeoLevel.Warning, [Limit("words", "Most words", LimitUnits.Words, 150)], ["body"]),
        Rule("about-in-first-paragraph", RuleGroups.Body, "Subject missing from the first paragraph",
            "The post's about concept isn't in its first paragraph.", SeoLevel.Warning, reads: ["body", "about"]),
        Rule("strong-match-missing", RuleGroups.Body, "Strong keyword match left out",
            "A concept in the headline, or several times in the body, isn't on the post.", SeoLevel.Warning,
            [Limit("minTimes", "Times in the body", LimitUnits.Times, 3)], ["headline", "body", "keywords", "about", "mentions"]),

        // Links
        Rule("internal-link", RuleGroups.Links, "Too few internal links",
            "The body links to fewer of the site's pages than the limit.", SeoLevel.Warning,
            [Limit("min", "Fewest", LimitUnits.Links, 1)], ["body"]),
        Rule("external-links", RuleGroups.Links, "Too many external links",
            "The body has more external links per hundred words than the limit.", SeoLevel.Warning,
            [Limit("perHundredWords", "Per 100 words", LimitUnits.Links, 1)], ["body"]),
        Rule("link-text", RuleGroups.Links, "Empty link text",
            "A link's text is empty, or only \"here\" / \"more\".", SeoLevel.Warning, reads: ["body"]),

        // Address
        Rule("slug-length", RuleGroups.Address, "Long slug",
            "The slug is longer than the limit (Content keeps 200 as the hard limit).", SeoLevel.Warning,
            [Limit("maxChars", "Longest", LimitUnits.Characters, 75)], ["slug"]),

        // Translations
        Rule("translation-complete", RuleGroups.Translations, "Translation incomplete",
            "A translation has no headline, description or slug of its own, or leaves out a social card text the original has.",
            SeoLevel.Warning, reads: ["headline", "description", "slug", "ogTitle", "ogDescription", "xTitle", "xDescription"]),

        // Authors and trust
        Rule("author-required", RuleGroups.Trust, "No author",
            "The post has neither a staff nor a guest author.", SeoLevel.Warning, reads: ["author"]),
        Rule("rich-result-complete", RuleGroups.Trust, "Rich result incomplete",
            "The post kind's rich result misses a property Google requires (a recipe without an image, an event without a start date).",
            SeoLevel.Warning),

        // The rendered page
        Rule("heading-structure", RuleGroups.Page, "Heading problems",
            "The rendered page has more or fewer than one <h1>, or skips heading levels.", SeoLevel.Warning),
        Rule("noindex-in-news", RuleGroups.Page, "Hidden news post",
            "A post in a news section is marked noindex.", SeoLevel.Warning, reads: ["noindex"])
    ];

    private static readonly Dictionary<string, RuleDefinition> ByKey = BuiltIn.ToDictionary(r => r.Key, StringComparer.Ordinal);

    public static RuleDefinition? Find(string key) => ByKey.GetValueOrDefault(key);
}
