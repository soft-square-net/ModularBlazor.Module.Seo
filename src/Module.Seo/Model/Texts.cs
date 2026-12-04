using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Model;

/// <summary>
/// English texts the pages look up by value (the keys of i18n/ar.json): levels, rule groups, limit units, trust pages and
/// languages. Rule titles, descriptions and limit names come from the API in English and are looked up the same way.
/// </summary>
public static class Texts
{
    public static string Level(SeoLevel level) => level switch
    {
        SeoLevel.Off => "Off",
        SeoLevel.Warning => "Warning",
        SeoLevel.Blocks => "Blocks publishing",
        _ => level.ToString()
    };

    public static IReadOnlyList<SeoLevel> Levels { get; } = [SeoLevel.Off, SeoLevel.Warning, SeoLevel.Blocks];

    public static IReadOnlyDictionary<string, string> Groups { get; } = new Dictionary<string, string>
    {
        ["images"] = "Images",
        ["title"] = "Title",
        ["description"] = "Description",
        ["social"] = "Social cards",
        ["body"] = "Body",
        ["links"] = "Links",
        ["address"] = "Address",
        ["translations"] = "Translations",
        ["trust"] = "Authors and trust",
        ["page"] = "The rendered page"
    };

    public static string Group(string? group) => group is not null && Groups.TryGetValue(group, out var text) ? text : "Other rules";

    public static IReadOnlyDictionary<string, string> Units { get; } = new Dictionary<string, string>
    {
        ["characters"] = "characters",
        ["pixels"] = "pixels",
        ["words"] = "words",
        ["links"] = "links",
        ["times"] = "times"
    };

    public static IReadOnlyDictionary<string, string> TrustPages { get; } = new Dictionary<string, string>
    {
        ["publishingPrinciples"] = "Publishing principles",
        ["correctionsPolicy"] = "Corrections policy",
        ["ethicsPolicy"] = "Ethics policy",
        ["masthead"] = "Masthead",
        ["ownershipFundingInfo"] = "Ownership and funding",
        ["actionableFeedbackPolicy"] = "Feedback policy",
        ["verificationFactCheckingPolicy"] = "Fact-checking policy",
        ["unnamedSourcesPolicy"] = "Unnamed sources policy"
    };

    /// <summary>Languages the pages offer before the tenant names others; any other code can be added.</summary>
    public static IReadOnlyDictionary<string, string> KnownLanguages { get; } = new Dictionary<string, string>
    {
        ["ar"] = "العربية",
        ["en"] = "English",
        ["fr"] = "Français"
    };

    public static string LanguageName(string code) => KnownLanguages.TryGetValue(code, out var name) ? $"{name} ({code})" : code;

    /// <summary>The starter post kinds, offered when DynamicFields' list of kinds cannot be read.</summary>
    public static IReadOnlyList<string> StarterKinds { get; } =
        ["post.news", "post.article", "post.review", "post.photo-story", "post.video", "post.blog", "post.reportage", "post.other"];

    /// <summary>The crawler groups' titles on the site page (English keys).</summary>
    public static IReadOnlyDictionary<string, string> CrawlerGroups { get; } = new Dictionary<string, string>
    {
        [SiteForm.Search] = "Search engines",
        [SiteForm.AiAnswers] = "AI answers",
        [SiteForm.AiTraining] = "AI training"
    };

    /// <summary>What each crawler group is, on the site page (English keys).</summary>
    public static IReadOnlyDictionary<string, string> CrawlerGroupHelp { get; } = new Dictionary<string, string>
    {
        [SiteForm.Search] = "Crawlers that put the site's pages in search results.",
        [SiteForm.AiAnswers] = "AI assistants that read a page to answer a question, and link back to it.",
        [SiteForm.AiTraining] = "Crawlers that collect pages to train AI models. Blocked, tdmrep.json reserves the site's text and data mining rights."
    };

    /// <summary>The answers of a redirect (English keys).</summary>
    public static IReadOnlyDictionary<int, string> RedirectStatuses { get; } = new Dictionary<int, string>
    {
        [301] = "301 Moved for good",
        [302] = "302 Moved for now",
        [410] = "410 Gone"
    };
}
