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
        if (input.Count > MaxRules) problems.Add($"A policy sets at most {MaxRules} rules.");
        foreach (var setting in input)
        {
            if (setting is null) continue;
            var key = PolicyText.Key(setting.Rule);
            if (key is null || key.Length > KeyMaxLength || !PolicyText.KeyPattern().IsMatch(key))
            {
                problems.Add($"'{setting.Rule}' is not a rule key (lower-case words joined by '-' or '.').");
                continue;
            }
            if (!seen.Add(key))
            {
                problems.Add($"The rule '{key}' is set twice.");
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
                problems.Add($"'{language}' is not a language (like 'en' or 'ar').");
                continue;
            }
            if (profiles.ContainsKey(lang))
            {
                problems.Add($"The profile in '{lang}' is set twice.");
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
                problems.Add($"Crawlers: '{key}' is not a crawler group ({string.Join(", ", CrawlerGroups.All)}).");
            else groups[group] = allowed;
        }

        var crawlers = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, allowed) in site.Crawlers ?? new Dictionary<string, bool>())
        {
            var token = PolicyText.Text(key);
            if (token is null || !PolicyText.UserAgentPattern().IsMatch(token))
                problems.Add($"Crawlers: '{key}' is not a crawler's user-agent token (letters, digits, '-', '_' and '.', like GPTBot).");
            else if (crawlers.ContainsKey(token)) problems.Add($"Crawlers: '{token}' is set twice.");
            else crawlers[CrawlerCatalog.Find(token)?.UserAgent ?? token] = allowed;
        }
        if (crawlers.Count > SiteSettings.MaxCrawlers) problems.Add($"Crawlers: at most {SiteSettings.MaxCrawlers} crawlers can be set one by one.");

        var paths = new List<string>();
        foreach (var value in site.Disallow ?? [])
        {
            var path = PolicyText.Text(value);
            if (path is null) continue;
            if (!path.StartsWith('/')) path = "/" + path;
            if (path.Length > SiteSettings.PathMaxLength || path.StartsWith("//", StringComparison.Ordinal) || path.Any(c => c is '#' or '\\' ||char.IsWhiteSpace(c) || char.IsControl(c)))
                problems.Add($"Crawlers: '{value}' is not a path on the site to keep crawlers out of (like /search).");
            else if (!paths.Contains(path, StringComparer.Ordinal)) paths.Add(path);
        }
        if (paths.Count > SiteSettings.MaxDisallow) problems.Add($"Crawlers: at most {SiteSettings.MaxDisallow} paths can be kept out.");

        var lines = new List<string>();
        foreach (var value in site.RobotsLines ?? [])
        {
            var line = value?.Trim();
            if (string.IsNullOrEmpty(line)) continue;
            if (line.Length > SiteSettings.LineMaxLength || line.Any(char.IsControl))
                problems.Add($"robots.txt: the line '{Short(line)}' is longer than {SiteSettings.LineMaxLength} characters or holds a control character.");
            else lines.Add(line);
        }
        if (lines.Count > SiteSettings.MaxRobotsLines) problems.Add($"robots.txt: at most {SiteSettings.MaxRobotsLines} extra lines.");

        var leaveOut = new List<string>();
        foreach (var value in site.SitemapLeaveOut ?? [])
        {
            var path = PolicyText.Text(value);
            if (path is null) continue;
            path = "/" + path.Trim('/');
            if (path == "/" || path.Length > SiteSettings.PathMaxLength || path.Contains("//", StringComparison.Ordinal)
                || path.Any(c => c is '#' or '?' or '*' or '$' or '\\' || char.IsWhiteSpace(c) || char.IsControl(c)))
                problems.Add($"Sitemaps: '{value}' is not an address prefix to leave out of the sitemaps (like /opinion).");
            else if (!leaveOut.Contains(path, StringComparer.Ordinal)) leaveOut.Add(path);
        }
        if (leaveOut.Count > SiteSettings.MaxSitemapLeaveOut) problems.Add($"Sitemaps: at most {SiteSettings.MaxSitemapLeaveOut} prefixes can be left out.");

        if (site.ThinTagThreshold is < 0 or > SiteSettings.MaxThinTagThreshold)
            problems.Add($"Tag pages: the thin-tag threshold is {site.ThinTagThreshold}; it must be between 0 and {SiteSettings.MaxThinTagThreshold}.");

        return new SiteSettings(groups.Count == 0 ? null : groups, crawlers.Count == 0 ? null : crawlers, paths.Count == 0 ? null : paths,
            lines.Count == 0 ? null : lines, site.ThinTagThreshold, site.LlmsTxt, leaveOut.Count == 0 ? null : leaveOut);
    }

    /// <summary>AMP and the primary host written the stored way: the host in lower case.</summary>
    private static PublicationSettings? Publication(PublicationSettings? publication, List<string> problems)
    {
        if (publication is null) return null;
        var host = PolicyText.Key(publication.PrimaryHost);
        if (host is not null && !PolicyText.HostPattern().IsMatch(host))
            problems.Add($"The primary host '{publication.PrimaryHost}' is not a host name (like www.example.com, without https://).");
        return new PublicationSettings(publication.Amp, host);
    }

    private static string Short(string text) => text.Length <= 40 ? text : text[..40] + "…";

    /// <summary>The keyword link settings written the stored way: <c>rel</c> words in lower case and once each, the tag prefix as a path without a trailing <c>/</c>.</summary>
    private static LinkingSettings? Linking(LinkingSettings? linking, List<string> problems)
    {
        if (linking is null) return null;
        if (linking.MaxLinks is < 0 or > LinkingSettings.MaxLinksLimit)
            problems.Add($"Keyword links: links per post is {linking.MaxLinks}; it must be between 0 and {LinkingSettings.MaxLinksLimit}.");

        var rel = new List<string>();
        foreach (var word in (linking.Rel ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()))
        {
            if (!LinkingSettings.RelValues.Contains(word)) problems.Add($"Keyword links: '{word}' is not a rel value ({string.Join(", ", LinkingSettings.RelValues)}).");
            else if (!rel.Contains(word)) rel.Add(word);
        }

        string? prefix = null;
        if (PolicyText.Text(linking.TagPrefix) is { } text)
        {
            prefix = "/" + text.Trim('/');
            if (prefix == "/")
                problems.Add("Keyword links: the tag prefix can not be the site's root (tag pages would take posts' addresses); use a path like /tag.");
            else if (prefix.Length > LinkingSettings.TagPrefixMaxLength || !IsSitePath(prefix) || prefix.Contains("//", StringComparison.Ordinal)
                || prefix.IndexOfAny(['?', '#', ' ', '\\']) >= 0)
                problems.Add($"Keyword links: the tag prefix '{linking.TagPrefix}' is not a path on the site (like /tag).");
        }
        return new LinkingSettings(linking.Enabled, linking.MaxLinks, rel.Count == 0 ? null : string.Join(' ', rel), prefix);
    }

    private static void CheckLevel(SeoLevel level, string rule, List<string> problems)
    {
        if (!Enum.IsDefined(level)) problems.Add($"The rule '{rule}' has no level off, warning or blocks.");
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
                problems.Add($"The rule '{where}' has no limit '{key}' (it takes {LimitNames(definition)}).");
            else if (key.Length is 0 or > KeyMaxLength)
                problems.Add($"A limit of '{where}' has no name.");
            else if (value is < 0 or > MaxLimit)
                problems.Add($"The limit '{key}' of '{where}' is {value}; it must be between 0 and {MaxLimit}.");
            else
                result[key] = value;
        }
        return result.Count == 0 ? null : result;
    }

    private static string LimitNames(RuleDefinition definition) =>
        definition.Limits.Count == 0 ? "none" : string.Join(", ", definition.Limits.Select(l => l.Key));

    private static IReadOnlyList<RuleOverride>? Overrides(IReadOnlyList<RuleOverride>? overrides, RuleDefinition? definition, string rule,
        List<string> problems)
    {
        if (overrides is null || overrides.Count == 0) return null;
        if (overrides.Count > MaxOverrides) problems.Add($"The rule '{rule}' has more than {MaxOverrides} overrides.");
        var result = new List<RuleOverride>();
        var seen = new HashSet<(string?, string?)>();
        foreach (var o in overrides)
        {
            if (o is null) continue;
            var kind = PolicyText.Key(o.PostKind);
            var lang = PolicyText.Language(o.Language);
            var where = $"'{rule}' for {Describe(kind, lang)}";
            if (kind is null && lang is null)
            {
                problems.Add($"An override of '{rule}' names neither a post kind nor a language.");
                continue;
            }
            if (kind is not null && (kind.Length > KeyMaxLength || !PolicyText.KeyPattern().IsMatch(kind)))
                problems.Add($"'{o.PostKind}' is not a post kind key (like 'post.news').");
            if (lang is not null && !PolicyText.LanguagePattern().IsMatch(lang))
                problems.Add($"'{o.Language}' is not a language (like 'en' or 'ar').");
            if (!seen.Add((kind, lang)))
            {
                problems.Add($"The rule {where} is overridden twice.");
                continue;
            }
            if (o.Level is { } level) CheckLevel(level, rule, problems);
            var limits = Limits(o.Limits, definition, where, problems);
            if (o.Level is null && limits is null)
            {
                problems.Add($"The override of {where} changes neither the level nor a limit.");
                continue;
            }
            result.Add(new RuleOverride(kind, lang, o.Level, limits));
        }
        return result.Count == 0 ? null : result;
    }

    private static string Describe(string? kind, string? lang) =>
        (kind, lang) switch
        {
            ({ } k, { } l) => $"{k} in {l}",
            ({ } k, null) => k,
            (null, { } l) => $"language {l}",
            _ => "every post"
        };

    private static PublicationProfile Profile(PublicationProfile profile, string lang, List<string> problems)
    {
        var name = Bounded(profile.Name, "name", lang, problems);
        var alternateName = Bounded(profile.AlternateName, "alternate name", lang, problems);
        var newsName = Bounded(profile.GoogleNewsName, "Google News name", lang, problems);
        var description = PolicyText.Text(profile.Description);
        if (description is { Length: > DescriptionMaxLength })
            problems.Add($"The profile in '{lang}': the home page's description is longer than {DescriptionMaxLength} characters.");

        var sameAs = new List<string>();
        foreach (var link in profile.SameAs ?? [])
        {
            var url = PolicyText.Text(link);
            if (url is null) continue;
            if (!IsAbsoluteUrl(url)) problems.Add($"The profile in '{lang}': '{url}' is not an http(s) address.");
            else if (!sameAs.Contains(url, StringComparer.OrdinalIgnoreCase)) sameAs.Add(url);
        }
        if (sameAs.Count > MaxSameAs) problems.Add($"The profile in '{lang}' lists more than {MaxSameAs} profiles elsewhere.");

        var host = PolicyText.Key(profile.PrimaryHost);
        if (host is not null && !PolicyText.HostPattern().IsMatch(host))
            problems.Add($"The profile in '{lang}': the host '{profile.PrimaryHost}' is not a host name (like ar.example.com, without https://).");

        var pages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in profile.TrustPages ?? new Dictionary<string, string>())
        {
            var url = PolicyText.Text(value);
            if (url is null) continue;
            var page = TrustPageKeys.All.FirstOrDefault(k => string.Equals(k, key?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (page is null) problems.Add($"The profile in '{lang}': '{key}' is not a trust page ({string.Join(", ", TrustPageKeys.All)}).");
            else if (!IsAbsoluteUrl(url) && !IsSitePath(url)) problems.Add($"The profile in '{lang}': the {page} link '{url}' is neither an http(s) address nor a path on the site (/about/ethics).");
            else pages[page] = url;
        }

        var handle = PolicyText.Text(profile.XHandle);
        if (handle is not null)
        {
            if (!PolicyText.XHandlePattern().IsMatch(handle)) problems.Add($"The profile in '{lang}': '{handle}' is not an X handle (like @publication).");
            else if (!handle.StartsWith('@')) handle = "@" + handle;
        }

        return new PublicationProfile(name, alternateName, Image(profile.Logo, "logo", lang, problems), Image(profile.AmpLogo, "AMP logo", lang, problems),
            sameAs.Count == 0 ? null : sameAs, host, pages.Count == 0 ? null : pages, handle, newsName, description);
    }

    private static ProfileImage? Image(ProfileImage? image, string what, string lang, List<string> problems)
    {
        var url = PolicyText.Text(image?.Url);
        if (image is null || url is null) return null;
        if (url.Length > UrlMaxLength || (!IsAbsoluteUrl(url) && !IsSitePath(url)))
            problems.Add($"The profile in '{lang}': the {what} '{url}' is neither an http(s) address nor a path on the site.");
        if (image.Width is < 1 || image.Height is < 1) problems.Add($"The profile in '{lang}': the {what}'s size must be positive.");
        return new ProfileImage(PolicyText.Text(image.AssetId), url, image.Width, image.Height);
    }

    private static string? Bounded(string? value, string what, string lang, List<string> problems)
    {
        var text = PolicyText.Text(value);
        if (text is { Length: > NameMaxLength }) problems.Add($"The profile in '{lang}': the {what} is longer than {NameMaxLength} characters.");
        return text;
    }

    private static bool IsAbsoluteUrl(string url) =>
        url.Length <= UrlMaxLength && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    private static bool IsSitePath(string url) =>
        url.Length <= UrlMaxLength && url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal) && Uri.TryCreate(url, UriKind.Relative, out _);
}
