using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>
/// The site as crawlers see it (site-and-crawl.md, "Robots and AI crawlers" and "Site pages"; phase 3): which crawlers
/// may read it, by group and one by one, the paths kept out, extra <c>robots.txt</c> lines, when a tag page is thin, and
/// whether <c>llms.txt</c> is served. Part of the policy document (<c>site</c>), so it is versioned with the rules.
/// </summary>
/// <param name="Groups">Allowed (true) or blocked (false) per crawler group (<see cref="CrawlerGroups"/>); a group left out
/// takes its default (search and AI answers allowed, AI training blocked).</param>
/// <param name="Crawlers">Overrides per crawler, by its user-agent token (<c>GPTBot</c>: true): wins over its group. A token
/// the shipped list does not know is allowed too (a crawler of the tenant's own), with no group.</param>
/// <param name="Disallow">Paths every crawler is kept out of (<c>/search</c>, <c>/drafts/</c>).</param>
/// <param name="RobotsLines">Extra lines added at the end of <c>robots.txt</c> as they are.</param>
/// <param name="ThinTagThreshold">A tag page with fewer posts than this is <c>noindex</c> and left out of the sitemaps
/// (its link still works); 0: no tag page is thin.</param>
/// <param name="LlmsTxt">Whether <c>/llms.txt</c> is served (off by default): the publication profile, the sections and
/// recent cornerstones.</param>
/// <param name="SitemapLeaveOut">Address prefixes left out of the sitemaps (wave 10b), matched after the language
/// (<c>/opinion</c> leaves out <c>/ar/opinion/…</c> and <c>/en/opinion/…</c>) and as written (<c>/ar/opinion</c>). The
/// pages stay indexable; the paths kept out (<see cref="Disallow"/>) are left out of the sitemaps too.</param>
/// <param name="NewsSitemapLeaveOutKinds">Post kinds (<c>post.recipe</c>) left out of <c>sitemap-news.xml</c> only; none by
/// default. Their pages stay indexable and in the other sitemaps.</param>
public sealed record SiteSettings(
    IReadOnlyDictionary<string, bool>? Groups = null,
    IReadOnlyDictionary<string, bool>? Crawlers = null,
    IReadOnlyList<string>? Disallow = null,
    IReadOnlyList<string>? RobotsLines = null,
    int ThinTagThreshold = SiteSettings.StarterThinTagThreshold,
    bool LlmsTxt = false,
    IReadOnlyList<string>? SitemapLeaveOut = null,
    IReadOnlyList<string>? NewsSitemapLeaveOutKinds = null)
{
    public const int StarterThinTagThreshold = 3;
    public const int MaxThinTagThreshold = 1000;
    public const int MaxCrawlers = 200;
    public const int MaxDisallow = 100;
    public const int MaxRobotsLines = 100;
    public const int MaxSitemapLeaveOut = 100;
    public const int MaxNewsSitemapLeaveOutKinds = 100;
    public const int PathMaxLength = 200;
    public const int LineMaxLength = 500;

    /// <summary>The starter settings: every group at its default, no overrides, thin tags under 3 posts, no <c>llms.txt</c>.</summary>
    public static SiteSettings Starter { get; } = new();

    /// <summary>Whether <paramref name="group"/> is allowed: this policy's choice, else the group's default.</summary>
    public bool Allows(string group) =>
        Groups is not null && Groups.TryGetValue(group, out var allowed) ? allowed : CrawlerGroups.Default(group);

    /// <summary>Whether the crawler with <paramref name="userAgent"/> may read the site: its override, else its group's choice.</summary>
    public bool Allows(Crawler crawler) =>
        Crawlers?.FirstOrDefault(c => string.Equals(c.Key, crawler.UserAgent, StringComparison.OrdinalIgnoreCase)) is { Key: not null } o
            ? o.Value
            : Allows(crawler.Group);

    /// <summary>Whether posts of <paramref name="postKind"/> are left out of the news sitemap.</summary>
    public bool LeavesOutOfNewsSitemap(string? postKind) =>
        postKind is not null && NewsSitemapLeaveOutKinds?.Contains(postKind, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Whether the address <paramref name="path"/> (<c>/ar/opinion/x</c>, decoded) is left out of the sitemaps: a path kept
    /// out of <c>robots.txt</c> matches it the way crawlers match it (a prefix, with <c>*</c> and a closing <c>$</c>), a
    /// sitemap prefix left out when the address is that path or below it, as written or after the language segment.
    /// </summary>
    public bool LeavesOutOfSitemaps(string path)
    {
        foreach (var kept in Disallow ?? [])
            if (RobotsMatch(path, kept)) return true;
        if (SitemapLeaveOut is not { Count: > 0 } leaveOut) return false;
        var slash = path.IndexOf('/', 1);
        var afterLanguage = slash > 0 ? path[slash..] : null;
        foreach (var prefix in leaveOut)
            if (Under(path, prefix) || (afterLanguage is not null && Under(afterLanguage, prefix))) return true;
        return false;
    }

    private static bool Under(string path, string prefix)
    {
        var p = prefix.TrimEnd('/');
        return p.Length == 0 || path == p || path.StartsWith(p + "/", StringComparison.Ordinal);
    }

    /// <summary>robots.txt's path matching: a prefix, where <c>*</c> is any text and a closing <c>$</c> the end.</summary>
    private static bool RobotsMatch(string path, string pattern)
    {
        if (pattern.IndexOfAny(['*', '$']) < 0) return path.StartsWith(pattern, StringComparison.Ordinal);
        var anchored = pattern.EndsWith('$');
        var body = anchored ? pattern[..^1] : pattern;
        var regex = "^" + string.Join(".*", body.Split('*').Select(System.Text.RegularExpressions.Regex.Escape)) + (anchored ? "$" : "");
        return System.Text.RegularExpressions.Regex.IsMatch(path, regex, System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(50));
    }

    /// <summary>Whether AI training is allowed (the training group's choice): <c>tdmrep.json</c> follows it.</summary>
    [JsonIgnore]
    public bool AllowsTraining => Allows(CrawlerGroups.AiTraining);
}

/// <summary>
/// The site's identity beyond one language (site-and-crawl.md, "The publication profile" and "AMP"; phase 3): whether
/// posts have AMP pages, and the primary host. Part of the policy document (<c>publication</c>), edited on the publication
/// profile page. Each language may name its own host (<see cref="PublicationProfile.PrimaryHost"/>).
/// </summary>
/// <param name="Amp">Whether posts have AMP pages (<c>/amp/…</c> and <c>amphtml</c>); off for new tenants. Off, Site
/// answers <c>/amp/…</c> with 301 to the post's page and the editors hide the AMP view and trees.</param>
/// <param name="PrimaryHost">The host canonical addresses, sitemaps and hreflang use (<c>www.example.com</c>); other site
/// hosts answer 301 to it. A language's own host wins for that language.</param>
public sealed record PublicationSettings(bool Amp = false, string? PrimaryHost = null)
{
    /// <summary>The starter settings: no AMP, no primary host (the tenant's first host name is used).</summary>
    public static PublicationSettings Starter { get; } = new();
}

/// <summary>A crawler of the shipped list: its user-agent token, its group, and who runs it.</summary>
public sealed record Crawler(string UserAgent, string Group, string Operator);

/// <summary>The crawler groups of <see cref="SiteSettings.Groups"/>, with their defaults.</summary>
public static class CrawlerGroups
{
    /// <summary>Search engines (Googlebot, Bingbot, …): allowed by default.</summary>
    public const string Search = "search";

    /// <summary>AI answers that link back to the source (OAI-SearchBot, ChatGPT-User, PerplexityBot, …): allowed by default.</summary>
    public const string AiAnswers = "ai-answers";

    /// <summary>AI training (GPTBot, Google-Extended, ClaudeBot, CCBot, …): blocked by default.</summary>
    public const string AiTraining = "ai-training";

    public static IReadOnlyList<string> All { get; } = [Search, AiAnswers, AiTraining];

    public static bool Default(string group) => group != AiTraining;
}

/// <summary>
/// The crawlers Module.Seo knows, by group: shipped and updated with the module (a release adds the new ones), so a
/// tenant's choice per group covers crawlers that appear later. The policy can override any of them, or name others.
/// </summary>
public static class CrawlerCatalog
{
    public static IReadOnlyList<Crawler> All { get; } =
    [
        // Search engines.
        new("Googlebot", CrawlerGroups.Search, "Google"),
        new("Bingbot", CrawlerGroups.Search, "Microsoft"),
        new("Applebot", CrawlerGroups.Search, "Apple"),
        new("DuckDuckBot", CrawlerGroups.Search, "DuckDuckGo"),
        new("YandexBot", CrawlerGroups.Search, "Yandex"),
        new("Baiduspider", CrawlerGroups.Search, "Baidu"),
        new("Slurp", CrawlerGroups.Search, "Yahoo"),
        new("Qwantbot", CrawlerGroups.Search, "Qwant"),

        // AI answers: fetch a page to answer a question, and link back to it.
        new("OAI-SearchBot", CrawlerGroups.AiAnswers, "OpenAI"),
        new("ChatGPT-User", CrawlerGroups.AiAnswers, "OpenAI"),
        new("PerplexityBot", CrawlerGroups.AiAnswers, "Perplexity"),
        new("Perplexity-User", CrawlerGroups.AiAnswers, "Perplexity"),
        new("Claude-SearchBot", CrawlerGroups.AiAnswers, "Anthropic"),
        new("Claude-User", CrawlerGroups.AiAnswers, "Anthropic"),
        new("DuckAssistBot", CrawlerGroups.AiAnswers, "DuckDuckGo"),
        new("MistralAI-User", CrawlerGroups.AiAnswers, "Mistral"),

        // AI training: collect pages to train models.
        new("GPTBot", CrawlerGroups.AiTraining, "OpenAI"),
        new("Google-Extended", CrawlerGroups.AiTraining, "Google"),
        new("ClaudeBot", CrawlerGroups.AiTraining, "Anthropic"),
        new("anthropic-ai", CrawlerGroups.AiTraining, "Anthropic"),
        new("CCBot", CrawlerGroups.AiTraining, "Common Crawl"),
        new("Applebot-Extended", CrawlerGroups.AiTraining, "Apple"),
        new("Bytespider", CrawlerGroups.AiTraining, "ByteDance"),
        new("Meta-ExternalAgent", CrawlerGroups.AiTraining, "Meta"),
        new("cohere-training-data-crawler", CrawlerGroups.AiTraining, "Cohere"),
        new("Diffbot", CrawlerGroups.AiTraining, "Diffbot"),
        new("Timpibot", CrawlerGroups.AiTraining, "Timpi"),
        new("omgili", CrawlerGroups.AiTraining, "Webz.io")
    ];

    /// <summary>The shipped crawler with this user-agent token (any case), or null.</summary>
    public static Crawler? Find(string? userAgent) =>
        All.FirstOrDefault(c => string.Equals(c.UserAgent, userAgent?.Trim(), StringComparison.OrdinalIgnoreCase));
}
