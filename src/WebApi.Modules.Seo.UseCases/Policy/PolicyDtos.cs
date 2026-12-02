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
public sealed record PolicyDto(
    int Version,
    bool IsStarter,
    string? SavedBy,
    DateTimeOffset? SavedAt,
    string? Comment,
    IReadOnlyList<RuleSetting> Rules,
    IReadOnlyDictionary<string, PublicationProfile> Profiles,
    IReadOnlyList<string> NewRules,
    IReadOnlyList<string> UnavailableRules)
{
    public static PolicyDto From(PolicySnapshot snapshot, IRuleCatalog catalog)
    {
        var named = snapshot.Policy.Rules.Select(r => r.Rule).ToHashSet(StringComparer.Ordinal);
        var added = catalog.Rules.Where(r => !named.Contains(r.Key)).ToList();
        var rules = snapshot.Policy.Rules.Concat(added.Select(StarterPolicy.Setting)).ToList();
        return new PolicyDto(snapshot.Version, snapshot.IsStarter, snapshot.SavedBy, snapshot.SavedAt, snapshot.Comment, rules,
            snapshot.Policy.Profiles, snapshot.IsStarter ? [] : [.. added.Select(r => r.Key)],
            [.. snapshot.Policy.Rules.Where(r => catalog.Find(r.Rule) is null).Select(r => r.Rule)]);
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
public sealed record ResolvedPolicyDto(int Version, string? PostKind, string? Language, IReadOnlyList<ResolvedRule> Rules, PublicationProfile? Profile);
