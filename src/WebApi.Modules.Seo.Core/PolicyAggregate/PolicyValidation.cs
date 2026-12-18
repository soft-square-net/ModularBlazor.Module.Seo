using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>How keys and languages are written in a policy: trimmed, lower case, null when empty.</summary>
public static partial class PolicyText
{
    public static string? Key(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    /// <summary>A language tag as the platform writes it: <c>ar</c>, <c>en</c>, <c>pt-br</c>.</summary>
    public static string? Language(string? value) => Key(value)?.Replace('_', '-');

    public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$")]
    public static partial Regex KeyPattern();

    [GeneratedRegex("^[a-z]{2,3}(-[a-z0-9]{2,8})*$")]
    public static partial Regex LanguagePattern();

    [GeneratedRegex(@"^(?=.{1,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*(:[0-9]{1,5})?$")]
    public static partial Regex HostPattern();

    [GeneratedRegex("^@?[A-Za-z0-9_]{1,15}$")]
    public static partial Regex XHandlePattern();

    /// <summary>A crawler's user-agent token as <c>robots.txt</c> names it: <c>GPTBot</c>, <c>Google-Extended</c>.</summary>
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")]
    public static partial Regex UserAgentPattern();
}

/// <summary>
/// Checks a policy before it is saved and writes it the one way it is stored: keys and languages in lower case, text
/// trimmed, empty parts left out, the X handle with its <c>@</c>. Every problem is reported, not just the first.
/// </summary>
public static class PolicyValidation
{
    public const int KeyMaxLength = 100;
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 500;
    public const int UrlMaxLength = 2000;
    public const int MaxSameAs = 20;
    public const int MaxLimit = 100_000;
    public const int MaxRules = 500;
    public const int MaxOverrides = 100;

    /// <summary>The policy written the stored way, and what is wrong with it (empty when it may be saved).</summary>
    public static (PolicyDocument Policy, IReadOnlyList<string> Problems) Normalize(PolicyDocument policy, Func<string, RuleDefinition?> findRule)
    {
        var problems = new List<string>();
        var rules = new List<RuleSetting>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var input = policy.Rules ?? [];
        if (input.Count > MaxRules) problems.Add(Texts.T("A policy sets at most {0} rules.", MaxRules));
        foreach (var setting in input)
        {
            if (setting is null) continue;
            var key = PolicyText.Key(setting.Rule);
            if (key is null || key.Length > KeyMaxLength || !PolicyText.KeyPattern().IsMatch(key))
            {
                problems.Add(Texts.T("'{0}' is not a rule key (lower-case words joined by '-' or '.').", setting.Rule));
                continue;
            }
            if (!seen.Add(key))
            {
                problems.Add(Texts.T("The rule '{0}' is set twice.", key));
                continue;
            }
            var definition = findRule(key);
            CheckLevel(setting.Level, key, problems);
            var limits = Limits(setting.Limits, definition, key, problems);
            var overrides = Overrides(setting.Overrides, definition, key, problems);
            rules.Add(new RuleSetting(key, setting.Level, limits, overrides));
        }

        var profiles = new Dictionary<string, PublicationProfile>(StringComparer.Ordinal);
        foreach (var (language, profile) in policy.Profiles ?? new Dictionary<string, PublicationProfile>())
        {
            var lang = PolicyText.Language(language);
            if (lang is null || !PolicyText.LanguagePattern().IsMatch(lang))
            {
                problems.Add(Texts.T("'{0}' is not a language (like 'en' or 'ar').", language));
                continue;
            }
            if (profiles.ContainsKey(lang))
            {
                problems.Add(Texts.T("The profile in '{0}' is set twice.", lang));
                continue;
            }
            if (profile is null) continue;
            profiles[lang] = Profile(profile, lang, problems);
        }

        return (new PolicyDocument(rules, profiles, Linking(policy.Linking, problems), Site(policy.Site, problems),
            Publication(policy.Publication, problems)), problems);
    }

    /// <summary>
    /// The site settings written the stored way: group keys in lower case, crawler tokens as the shipped list writes them
    /// (a token it does not know as typed), paths with a leading <c>/</c>, empty lines and duplicates left out.
    /// </summary>
    private static SiteSettings? Site(SiteSettings? site, List<string> problems)
    {
        if (site is null) return null;

        var groups = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var (key, allowed) in site.Groups ?? new Dictionary<string, bool>())
        {
            var group = PolicyText.Key(key);
            if (group is null || !CrawlerGroups.All.Contains(group))
                problems.Add(Texts.T("Crawlers: '{0}' is not a crawler group ({1}).", key, string.Join(", ", CrawlerGroups.All)));
            else groups[group] = allowed;
        }

        var crawlers = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, allowed) in site.Crawlers ?? new Dictionary<string, bool>())
        {
            var token = PolicyText.Text(key);
            if (token is null || !PolicyText.UserAgentPattern().IsMatch(token))
                problems.Add(Texts.T("Crawlers: '{0}' is not a crawler's user-agent token (letters, digits, '-', '_' and '.', like GPTBot).", key));
            else if (crawlers.ContainsKey(token)) problems.Add(Texts.T("Crawlers: '{0}' is set twice.", token));
            else crawlers[CrawlerCatalog.Find(token)?.UserAgent ?? token] = allowed;
        }
        if (crawlers.Count > SiteSettings.MaxCrawlers) problems.Add(Texts.T("Crawlers: at most {0} crawlers can be set one by one.", SiteSettings.MaxCrawlers));

        var paths = new List<string>();
        foreach (var value in site.Disallow ?? [])
        {
            var path = PolicyText.Text(value);
            if (path is null) continue;
            if (!path.StartsWith('/')) path = "/" + path;
            if (path.Length > SiteSettings.PathMaxLength || path.StartsWith("//", StringComparison.Ordinal) || path.Any(c => c is '#' or '\\' ||char.IsWhiteSpace(c) || char.IsControl(c)))
                problems.Add(Texts.T("Crawlers: '{0}' is not a path on the site to keep crawlers out of (like /search).", value));
            else if (!paths.Contains(path, StringComparer.Ordinal)) paths.Add(path);
        }
        if (paths.Count > SiteSettings.MaxDisallow) problems.Add(Texts.T("Crawlers: at most {0} paths can be kept out.", SiteSettings.MaxDisallow));

        var lines = new List<string>();
        foreach (var value in site.RobotsLines ?? [])
        {
            var line = value?.Trim();
            if (string.IsNullOrEmpty(line)) continue;
            if (line.Length > SiteSettings.LineMaxLength || line.Any(char.IsControl))
                problems.Add(Texts.T("robots.txt: the line '{0}' is longer than {1} characters or holds a control character.", Short(line), SiteSettings.LineMaxLength));
            else lines.Add(line);
        }
        if (lines.Count > SiteSettings.MaxRobotsLines) problems.Add(Texts.T("robots.txt: at most {0} extra lines.", SiteSettings.MaxRobotsLines));

        var leaveOut = new List<string>();
        foreach (var value in site.SitemapLeaveOut ?? [])
        {
            var path = PolicyText.Text(value);
            if (path is null) continue;
            path = "/" + path.Trim('/');
            if (path == "/" || path.Length > SiteSettings.PathMaxLength || path.Contains("//", StringComparison.Ordinal)
                || path.Any(c => c is '#' or '?' or '*' or '$' or '\\' || char.IsWhiteSpace(c) || char.IsControl(c)))
                problems.Add(Texts.T("Sitemaps: '{0}' is not an address prefix to leave out of the sitemaps (like /opinion).", value));
            else if (!leaveOut.Contains(path, StringComparer.Ordinal)) leaveOut.Add(path);
        }
        if (leaveOut.Count > SiteSettings.MaxSitemapLeaveOut) problems.Add(Texts.T("Sitemaps: at most {0} prefixes can be left out.", SiteSettings.MaxSitemapLeaveOut));

        var newsKinds = new List<string>();
        foreach (var value in site.NewsSitemapLeaveOutKinds ?? [])
        {
            var kind = PolicyText.Key(value);
            if (kind is null) continue;
            if (kind.Length > KeyMaxLength || !PolicyText.KeyPattern().IsMatch(kind))
                problems.Add(Texts.T("'{0}' is not a post kind key (like 'post.news').", value));
            else if (!newsKinds.Contains(kind, StringComparer.Ordinal)) newsKinds.Add(kind);
        }
        if (newsKinds.Count > SiteSettings.MaxNewsSitemapLeaveOutKinds)
            problems.Add(Texts.T("Sitemaps: at most {0} post kinds can be left out of the news sitemap.", SiteSettings.MaxNewsSitemapLeaveOutKinds));

        if (site.ThinTagThreshold is < 0 or > SiteSettings.MaxThinTagThreshold)
            problems.Add(Texts.T("Tag pages: the thin-tag threshold is {0}; it must be between 0 and {1}.", site.ThinTagThreshold, SiteSettings.MaxThinTagThreshold));

        return new SiteSettings(groups.Count == 0 ? null : groups, crawlers.Count == 0 ? null : crawlers, paths.Count == 0 ? null : paths,
            lines.Count == 0 ? null : lines, site.ThinTagThreshold, site.LlmsTxt, leaveOut.Count == 0 ? null : leaveOut,
            newsKinds.Count == 0 ? null : newsKinds);
    }

    /// <summary>AMP and the primary host written the stored way: the host in lower case.</summary>
    private static PublicationSettings? Publication(PublicationSettings? publication, List<string> problems)
    {
        if (publication is null) return null;
        var host = PolicyText.Key(publication.PrimaryHost);
        if (host is not null && !PolicyText.HostPattern().IsMatch(host))
            problems.Add(Texts.T("The primary host '{0}' is not a host name (like www.example.com, without https://).", publication.PrimaryHost));
        return new PublicationSettings(publication.Amp, host);
    }

    private static string Short(string text) => text.Length <= 40 ? text : text[..40] + "…";

    /// <summary>The keyword link settings written the stored way: <c>rel</c> words in lower case and once each, the tag prefix as a path without a trailing <c>/</c>.</summary>
    private static LinkingSettings? Linking(LinkingSettings? linking, List<string> problems)
    {
        if (linking is null) return null;
        if (linking.MaxLinks is < 0 or > LinkingSettings.MaxLinksLimit)
            problems.Add(Texts.T("Keyword links: links per post is {0}; it must be between 0 and {1}.", linking.MaxLinks, LinkingSettings.MaxLinksLimit));

        var rel = new List<string>();
        foreach (var word in (linking.Rel ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()))
        {
            if (!LinkingSettings.RelValues.Contains(word)) problems.Add(Texts.T("Keyword links: '{0}' is not a rel value ({1}).", word, string.Join(", ", LinkingSettings.RelValues)));
            else if (!rel.Contains(word)) rel.Add(word);
        }

        string? prefix = null;
        if (PolicyText.Text(linking.TagPrefix) is { } text)
        {
            prefix = "/" + text.Trim('/');
            if (prefix == "/")
                problems.Add(Texts.T("Keyword links: the tag prefix can not be the site's root (tag pages would take posts' addresses); use a path like /tag."));
            else if (prefix.Length > LinkingSettings.TagPrefixMaxLength || !IsSitePath(prefix) || prefix.Contains("//", StringComparison.Ordinal)
                || prefix.IndexOfAny(['?', '#', ' ', '\\']) >= 0)
                problems.Add(Texts.T("Keyword links: the tag prefix '{0}' is not a path on the site (like /tag).", linking.TagPrefix));
        }
        return new LinkingSettings(linking.Enabled, linking.MaxLinks, rel.Count == 0 ? null : string.Join(' ', rel), prefix);
    }

    private static void CheckLevel(SeoLevel level, string rule, List<string> problems)
    {
        if (!Enum.IsDefined(level)) problems.Add(Texts.T("The rule '{0}' has no level off, warning or blocks.", rule));
    }

    private static IReadOnlyDictionary<string, int>? Limits(IReadOnlyDictionary<string, int>? limits, RuleDefinition? definition, string where,
        List<string> problems)
    {
        if (limits is null || limits.Count == 0) return null;
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, value) in limits)
        {
            var key = name?.Trim() ?? "";
            if (definition is not null && definition.Limit(key) is null)
                problems.Add(Texts.T("The rule '{0}' has no limit '{1}' (it takes {2}).", where, key, LimitNames(definition)));
            else if (key.Length is 0 or > KeyMaxLength)
                problems.Add(Texts.T("A limit of '{0}' has no name.", where));
            else if (value is < 0 or > MaxLimit)
                problems.Add(Texts.T("The limit '{0}' of '{1}' is {2}; it must be between 0 and {3}.", key, where, value, MaxLimit));
            else
                result[key] = value;
        }
        return result.Count == 0 ? null : result;
    }

    private static string LimitNames(RuleDefinition definition) =>
        definition.Limits.Count == 0 ? Texts.T("none") : string.Join(", ", definition.Limits.Select(l => l.Key));

    private static IReadOnlyList<RuleOverride>? Overrides(IReadOnlyList<RuleOverride>? overrides, RuleDefinition? definition, string rule,
        List<string> problems)
    {
        if (overrides is null || overrides.Count == 0) return null;
        if (overrides.Count > MaxOverrides) problems.Add(Texts.T("The rule '{0}' has more than {1} overrides.", rule, MaxOverrides));
        var result = new List<RuleOverride>();
        var seen = new HashSet<(string?, string?)>();
        foreach (var o in overrides)
        {
            if (o is null) continue;
            var kind = PolicyText.Key(o.PostKind);
            var lang = PolicyText.Language(o.Language);
            var where = Texts.T("'{0}' for {1}", rule, Describe(kind, lang));
            if (kind is null && lang is null)
            {
                problems.Add(Texts.T("An override of '{0}' names neither a post kind nor a language.", rule));
                continue;
            }
            if (kind is not null && (kind.Length > KeyMaxLength || !PolicyText.KeyPattern().IsMatch(kind)))
                problems.Add(Texts.T("'{0}' is not a post kind key (like 'post.news').", o.PostKind));
            if (lang is not null && !PolicyText.LanguagePattern().IsMatch(lang))
                problems.Add(Texts.T("'{0}' is not a language (like 'en' or 'ar').", o.Language));
            if (!seen.Add((kind, lang)))
            {
                problems.Add(Texts.T("The rule {0} is overridden twice.", where));
                continue;
            }
            if (o.Level is { } level) CheckLevel(level, rule, problems);
            var limits = Limits(o.Limits, definition, where, problems);
            if (o.Level is null && limits is null)
            {
                problems.Add(Texts.T("The override of {0} changes neither the level nor a limit.", where));
                continue;
            }
            result.Add(new RuleOverride(kind, lang, o.Level, limits));
        }
        return result.Count == 0 ? null : result;
    }

    private static string Describe(string? kind, string? lang) =>
        (kind, lang) switch
        {
            ({ } k, { } l) => Texts.T("{0} in {1}", k, l),
            ({ } k, null) => k,
            (null, { } l) => Texts.T("language {0}", l),
            _ => Texts.T("every post")
        };

    private static PublicationProfile Profile(PublicationProfile profile, string lang, List<string> problems)
    {
        var name = Bounded(profile.Name, Texts.T("name"), lang, problems);
        var alternateName = Bounded(profile.AlternateName, Texts.T("alternate name"), lang, problems);
        var newsName = Bounded(profile.GoogleNewsName, Texts.T("Google News name"), lang, problems);
        var description = PolicyText.Text(profile.Description);
        if (description is { Length: > DescriptionMaxLength })
            problems.Add(Texts.T("The profile in '{0}': the home page's description is longer than {1} characters.", lang, DescriptionMaxLength));

        var sameAs = new List<string>();
        foreach (var link in profile.SameAs ?? [])
        {
            var url = PolicyText.Text(link);
            if (url is null) continue;
            if (!IsAbsoluteUrl(url)) problems.Add(Texts.T("The profile in '{0}': '{1}' is not an http(s) address.", lang, url));
            else if (!sameAs.Contains(url, StringComparer.OrdinalIgnoreCase)) sameAs.Add(url);
        }
        if (sameAs.Count > MaxSameAs) problems.Add(Texts.T("The profile in '{0}' lists more than {1} profiles elsewhere.", lang, MaxSameAs));

        var host = PolicyText.Key(profile.PrimaryHost);
        if (host is not null && !PolicyText.HostPattern().IsMatch(host))
            problems.Add(Texts.T("The profile in '{0}': the host '{1}' is not a host name (like ar.example.com, without https://).", lang, profile.PrimaryHost));

        var pages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in profile.TrustPages ?? new Dictionary<string, string>())
        {
            var url = PolicyText.Text(value);
            if (url is null) continue;
            var page = TrustPageKeys.All.FirstOrDefault(k => string.Equals(k, key?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (page is null) problems.Add(Texts.T("The profile in '{0}': '{1}' is not a trust page ({2}).", lang, key, string.Join(", ", TrustPageKeys.All)));
            else if (!IsAbsoluteUrl(url) && !IsSitePath(url)) problems.Add(Texts.T("The profile in '{0}': the {1} link '{2}' is neither an http(s) address nor a path on the site (/about/ethics).", lang, page, url));
            else pages[page] = url;
        }

        var handle = PolicyText.Text(profile.XHandle);
        if (handle is not null)
        {
            if (!PolicyText.XHandlePattern().IsMatch(handle)) problems.Add(Texts.T("The profile in '{0}': '{1}' is not an X handle (like @publication).", lang, handle));
            else if (!handle.StartsWith('@')) handle = "@" + handle;
        }

        return new PublicationProfile(name, alternateName, Image(profile.Logo, Texts.T("logo"), lang, problems), Image(profile.AmpLogo, Texts.T("AMP logo"), lang, problems),
            sameAs.Count == 0 ? null : sameAs, host, pages.Count == 0 ? null : pages, handle, newsName, description);
    }

    private static ProfileImage? Image(ProfileImage? image, string what, string lang, List<string> problems)
    {
        var url = PolicyText.Text(image?.Url);
        if (image is null || url is null) return null;
        if (url.Length > UrlMaxLength || (!IsAbsoluteUrl(url) && !IsSitePath(url)))
            problems.Add(Texts.T("The profile in '{0}': the {1} '{2}' is neither an http(s) address nor a path on the site.", lang, what, url));
        if (image.Width is < 1 || image.Height is < 1) problems.Add(Texts.T("The profile in '{0}': the {1}'s size must be positive.", lang, what));
        return new ProfileImage(PolicyText.Text(image.AssetId), url, image.Width, image.Height);
    }

    private static string? Bounded(string? value, string what, string lang, List<string> problems)
    {
        var text = PolicyText.Text(value);
        if (text is { Length: > NameMaxLength }) problems.Add(Texts.T("The profile in '{0}': the {1} is longer than {2} characters.", lang, what, NameMaxLength));
        return text;
    }

    private static bool IsAbsoluteUrl(string url) =>
        url.Length <= UrlMaxLength && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    private static bool IsSitePath(string url) =>
        url.Length <= UrlMaxLength && url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal) && Uri.TryCreate(url, UriKind.Relative, out _);
}
