using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Model;

/// <summary>
/// The site page's editable copy of the site settings: each crawler group allowed or blocked, each shipped crawler
/// following its group or overridden, crawlers of the tenant's own to block, the paths kept out, extra robots.txt lines,
/// the prefixes left out of the sitemaps, the post kinds left out of the news sitemap, the thin-tag threshold, <c>llms.txt</c>, and the tag pages' path (kept in the keyword link settings).
/// </summary>
public sealed class SiteForm
{
    public const string Search = "search";
    public const string AiAnswers = "ai-answers";
    public const string AiTraining = "ai-training";

    /// <summary>The groups in the order the page shows them.</summary>
    public static IReadOnlyList<string> GroupKeys { get; } = [Search, AiAnswers, AiTraining];

    /// <summary>Allowed per group.</summary>
    public Dictionary<string, bool> Groups { get; init; } = new() { [Search] = true, [AiAnswers] = true, [AiTraining] = false };

    /// <summary>Per shipped crawler: null follows its group, true allows it, false blocks it.</summary>
    public Dictionary<string, bool?> Overrides { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The shipped crawlers (from the API), by group.</summary>
    public IReadOnlyList<Crawler> Crawlers { get; init; } = [];

    /// <summary>Other crawlers to block, one user-agent token per line.</summary>
    public string? OwnBlocked { get; set; }

    /// <summary>Other crawlers allowed by name (kept as they are; the page does not edit them).</summary>
    public Dictionary<string, bool> OwnAllowed { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Paths kept out, one per line.</summary>
    public string? Disallow { get; set; }

    /// <summary>Extra robots.txt lines.</summary>
    public string? RobotsLines { get; set; }

    /// <summary>Address prefixes left out of the sitemaps, one per line.</summary>
    public string? SitemapLeaveOut { get; set; }

    /// <summary>Post kinds left out of the news sitemap.</summary>
    public HashSet<string> NewsLeaveOutKinds { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public int ThinTagThreshold { get; set; } = 3;
    public bool LlmsTxt { get; set; }

    /// <summary>The tag pages' path (<c>/tags</c>); empty: no tag pages.</summary>
    public string? TagPrefix { get; set; }

    public static SiteForm From(PolicyDto policy)
    {
        var site = policy.Site;
        var form = new SiteForm
        {
            Crawlers = policy.Crawlers ?? [],
            Disallow = Lines(site?.Disallow),
            RobotsLines = Lines(site?.RobotsLines),
            SitemapLeaveOut = Lines(site?.SitemapLeaveOut),
            ThinTagThreshold = site?.ThinTagThreshold ?? 3,
            LlmsTxt = site?.LlmsTxt ?? false,
            TagPrefix = policy.Linking?.TagPrefix
        };
        foreach (var kind in site?.NewsSitemapLeaveOutKinds ?? []) form.NewsLeaveOutKinds.Add(kind);
        foreach (var (group, allowed) in site?.Groups ?? new Dictionary<string, bool>()) form.Groups[group] = allowed;
        var own = new List<string>();
        foreach (var (token, allowed) in site?.Crawlers ?? new Dictionary<string, bool>())
        {
            if (form.Crawlers.Any(c => string.Equals(c.UserAgent, token, StringComparison.OrdinalIgnoreCase))) form.Overrides[token] = allowed;
            else if (allowed) form.OwnAllowed[token] = true;
            else own.Add(token);
        }
        form.OwnBlocked = own.Count == 0 ? null : string.Join("\n", own.Order(StringComparer.OrdinalIgnoreCase));
        return form;
    }

    /// <summary>Whether the crawler may read the site, as the form stands.</summary>
    public bool Allows(Crawler crawler) =>
        Overrides.TryGetValue(crawler.UserAgent, out var o) && o is { } allowed ? allowed : Groups.GetValueOrDefault(crawler.Group, true);

    public SiteSettings ToSettings()
    {
        var crawlers = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (token, value) in Overrides)
            if (value is { } allowed) crawlers[token] = allowed;
        foreach (var (token, allowed) in OwnAllowed) crawlers[token] = allowed;
        foreach (var token in Split(OwnBlocked)) crawlers[token] = false;
        var disallow = Split(Disallow);
        var lines = Split(RobotsLines);
        var leaveOut = Split(SitemapLeaveOut);
        return new SiteSettings
        {
            Groups = new Dictionary<string, bool>(Groups),
            Crawlers = crawlers.Count == 0 ? null : crawlers,
            Disallow = disallow.Count == 0 ? null : disallow,
            RobotsLines = lines.Count == 0 ? null : lines,
            ThinTagThreshold = ThinTagThreshold,
            LlmsTxt = LlmsTxt,
            SitemapLeaveOut = leaveOut.Count == 0 ? null : leaveOut,
            NewsSitemapLeaveOutKinds = NewsLeaveOutKinds.Count == 0 ? null : [.. NewsLeaveOutKinds.Order(StringComparer.Ordinal)]
        };
    }

    /// <summary>The keyword link settings with this form's tag pages' path, the rest as loaded.</summary>
    public LinkingSettings ToLinking(LinkingSettings? loaded) => new()
    {
        Enabled = loaded?.Enabled ?? true,
        MaxLinks = loaded?.MaxLinks ?? 10,
        Rel = loaded?.Rel,
        TagPrefix = string.IsNullOrWhiteSpace(TagPrefix) ? null : TagPrefix.Trim()
    };

    private static string? Lines(IReadOnlyList<string>? lines) => lines is { Count: > 0 } ? string.Join("\n", lines) : null;

    private static List<string> Split(string? text) =>
        [.. (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
}
