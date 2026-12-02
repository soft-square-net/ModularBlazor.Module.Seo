namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The keys of a post's root values the SEO panel reads and writes (design.md, "A post's SEO values"): the starter
/// <c>seo</c> values DynamicFields gives the starter kinds, and the two it reads for the fallbacks.
/// </summary>
public static class SeoKeys
{
    public const string SeoTitle = "seoTitle";
    public const string Description = "description";
    public const string OgTitle = "ogTitle";
    public const string OgDescription = "ogDescription";
    public const string OgImage = "ogImage";
    public const string XTitle = "xTitle";
    public const string XDescription = "xDescription";
    public const string XImage = "xImage";
    public const string Canonical = "canonical";
    public const string Noindex = "noindex";

    /// <summary>The post's headline (the field's title role; <c>name</c> in kinds without a headline).</summary>
    public const string Headline = "headline";
    public const string Name = "name";

    /// <summary>The lead image, the social cards' last fallback.</summary>
    public const string LeadImage = "image";

    /// <summary>The texts the panel edits, in the order it shows them.</summary>
    public static IReadOnlyList<string> Texts { get; } = [SeoTitle, Description, OgTitle, OgDescription, XTitle, XDescription];

    /// <summary>The images the panel edits.</summary>
    public static IReadOnlyList<string> Images { get; } = [OgImage, XImage];

    /// <summary>
    /// Values that are the same in every language (an address, a switch, a file): set on the post itself, never in a
    /// translation (DynamicFields translates only texts).
    /// </summary>
    public static IReadOnlyList<string> Shared { get; } = [OgImage, XImage, Canonical, Noindex];

    /// <summary>Every value the panel edits.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Texts, .. Images, Canonical, Noindex];

    public static bool IsPanelValue(string? key) => key is not null && All.Contains(key);

    /// <summary>The English label of a value, for the panel and for "go to" links (the keys of i18n/ar.json).</summary>
    public static string Label(string key) => key switch
    {
        SeoTitle => "SEO title",
        Description => "Description",
        OgTitle => "Open Graph title",
        OgDescription => "Open Graph description",
        OgImage => "Open Graph image",
        XTitle => "X title",
        XDescription => "X description",
        XImage => "X image",
        Canonical => "Canonical address",
        Noindex => "Keep out of search results (noindex)",
        Headline or Name => "Headline",
        LeadImage => "Lead image",
        "imageAlt" => "Lead image alternative text",
        "body" => "Body",
        "slug" => "Address (slug)",
        _ => key
    };
}
