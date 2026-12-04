using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>
/// A version of the tenant's policy, as the policy page edits it.
/// </summary>
/// <param name="Version">Its number; 0 is the starter policy of a tenant that never saved one. Send it back as <c>basedOn</c>.</param>
/// <param name="IsStarter">True when the tenant never saved a policy: this is the starter policy, not stored.</param>
/// <param name="SavedBy">Who saved this version (a user id); null for the starter policy.</param>
/// <param name="SavedAt">When.</param>
/// <param name="Comment">What the editor said about the change.</param>
/// <param name="Rules">Every rule of the catalog, and the rules of modules that are not installed the policy still names.</param>
/// <param name="Profiles">The publication profile per language.</param>
/// <param name="NewRules">Rules that exist but this version does not name (added since it was saved): shown at their starter setting.</param>
/// <param name="UnavailableRules">Rules this version names that no installed module provides: kept, never run.</param>
/// <param name="Linking">The keyword link settings: this version's, or the starter ones when it was saved before them.</param>
/// <param name="LinkingIsNew">True when this version was saved before the keyword link settings: <paramref name="Linking"/> shows the starter ones.</param>
/// <param name="Site">The site settings (crawlers, paths kept out, robots lines, thin tags, <c>llms.txt</c>): this version's, or the starter ones.</param>
/// <param name="Publication">AMP and the primary host: this version's, or the starter ones (no AMP).</param>
/// <param name="SiteIsNew">True when this version was saved before the site settings: <paramref name="Site"/> and <paramref name="Publication"/> show the starter ones.</param>
/// <param name="Crawlers">The crawlers Module.Seo ships, by group, for the site page.</param>
public sealed record PolicyDto(
    int Version,
    bool IsStarter,
    string? SavedBy,
    DateTimeOffset? SavedAt,
    string? Comment,
    IReadOnlyList<RuleSetting> Rules,
    IReadOnlyDictionary<string, PublicationProfile> Profiles,
    IReadOnlyList<string> NewRules,
    IReadOnlyList<string> UnavailableRules,
    LinkingSettings Linking,
    bool LinkingIsNew,
    SiteSettings Site,
    PublicationSettings Publication,
    bool SiteIsNew,
    IReadOnlyList<Crawler> Crawlers)
{
    public static PolicyDto From(PolicySnapshot snapshot, IRuleCatalog catalog)
    {
        var named = snapshot.Policy.Rules.Select(r => r.Rule).ToHashSet(StringComparer.Ordinal);
        var added = catalog.Rules.Where(r => !named.Contains(r.Key)).ToList();
        var rules = snapshot.Policy.Rules.Concat(added.Select(StarterPolicy.Setting)).ToList();
        return new PolicyDto(snapshot.Version, snapshot.IsStarter, snapshot.SavedBy, snapshot.SavedAt, snapshot.Comment, rules,
            snapshot.Policy.Profiles, snapshot.IsStarter ? [] : [.. added.Select(r => r.Key)],
            [.. snapshot.Policy.Rules.Where(r => catalog.Find(r.Rule) is null).Select(r => r.Rule)],
            snapshot.Policy.EffectiveLinking, !snapshot.IsStarter && snapshot.Policy.Linking is null,
            snapshot.Policy.EffectiveSite, snapshot.Policy.EffectivePublication, !snapshot.IsStarter && snapshot.Policy.Site is null,
            CrawlerCatalog.All);
    }
}

/// <summary>A version of the policy as stored (version 0: the starter policy, not stored).</summary>
public sealed record PolicySnapshot(int Version, bool IsStarter, string? SavedBy, DateTimeOffset? SavedAt, string? Comment, PolicyDocument Policy);

/// <summary>One line of the policy's history.</summary>
public sealed record PolicyVersionSummary(int Version, string SavedBy, DateTimeOffset SavedAt, string? Comment);

/// <summary>A page of the policy's history, newest first.</summary>
public sealed record PolicyVersionPage(IReadOnlyList<PolicyVersionSummary> Items, int Page, int PageSize, int Total);

/// <summary>The policy's rules for one post kind and language: what a check of such a post uses.</summary>
/// <param name="Version">The policy version they come from (1 is the starter policy the module saved).</param>
/// <param name="PostKind">The post kind asked for, or null for none in particular.</param>
/// <param name="Language">The language asked for, or null for none in particular.</param>
/// <param name="Rules">Every rule with its level and limits there.</param>
/// <param name="Profile">The publication profile in that language, when it has one.</param>
/// <param name="Linking">The keyword link settings (the same for every kind and language).</param>
/// <param name="SiteHost">The host readers reach the site on, for the search preview's address line: the profile's
/// primary host in that language, else another language's, else the tenant's first host name; null when none is known.</param>
public sealed record ResolvedPolicyDto(int Version, string? PostKind, string? Language, IReadOnlyList<ResolvedRule> Rules, PublicationProfile? Profile,
    LinkingSettings Linking, string? SiteHost);
