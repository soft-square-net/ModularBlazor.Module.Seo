namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>A rule as the policy sets it for one post kind and language: what a check uses.</summary>
/// <param name="Rule">The rule's key.</param>
/// <param name="Level">Off, warning or blocks, for this kind and language.</param>
/// <param name="Limits">Every limit the rule takes, with its value here.</param>
/// <param name="Available">False when no installed module provides the rule: it is skipped.</param>
/// <param name="FromPolicy">False when the policy does not name the rule (saved before it existed): its starter setting applies.</param>
public sealed record ResolvedRule(string Rule, SeoLevel Level, IReadOnlyDictionary<string, int> Limits, bool Available, bool FromPolicy);

/// <summary>
/// Works out each rule's level and limits for a post kind and language. Most specific first: an override for this kind
/// and this language, then one for the kind, then one for the language, then the rule itself; each value (the level,
/// every limit) comes from the most specific place that sets it. A rule of the catalog the policy does not name takes
/// its starter setting; a limit nothing sets takes the rule's starter value.
/// </summary>
public static class PolicyResolver
{
    public static IReadOnlyList<ResolvedRule> Resolve(PolicyDocument policy, IReadOnlyList<RuleDefinition> catalog, string? postKind, string? language)
    {
        var kind = PolicyText.Key(postKind);
        var lang = PolicyText.Language(language);
        var named = policy.Rules.ToDictionary(r => r.Rule, StringComparer.Ordinal);
        var result = new List<ResolvedRule>();

        foreach (var definition in catalog)
        {
            var fromPolicy = named.Remove(definition.Key, out var setting);
            result.Add(Resolve(setting ?? StarterPolicy.Setting(definition), definition, kind, lang, available: true, fromPolicy));
        }

        // Rules the policy names that no installed module provides: listed, never run.
        foreach (var setting in policy.Rules.Where(r => named.ContainsKey(r.Rule)))
            result.Add(Resolve(setting, null, kind, lang, available: false, fromPolicy: true));

        return result;
    }

    public static ResolvedRule Resolve(RuleSetting setting, RuleDefinition? definition, string? postKind, string? language,
        bool available = true, bool fromPolicy = true)
    {
        // Least specific first, so later ones overwrite.
        var layers = new List<(SeoLevel? Level, IReadOnlyDictionary<string, int>? Limits)> { (setting.Level, setting.Limits) };
        var overrides = setting.Overrides ?? [];
        layers.AddRange(Matching(overrides, o => o.PostKind is null && o.Language is not null && o.Language == language));
        layers.AddRange(Matching(overrides, o => o.PostKind is not null && o.Language is null && o.PostKind == postKind));
        layers.AddRange(Matching(overrides, o => o.PostKind is not null && o.Language is not null && o.PostKind == postKind && o.Language == language));

        var level = setting.Level;
        var limits = (definition?.Limits ?? []).ToDictionary(l => l.Key, l => l.Starter, StringComparer.Ordinal);
        foreach (var (layerLevel, layerLimits) in layers)
        {
            if (layerLevel is { } l) level = l;
            foreach (var (key, value) in layerLimits ?? new Dictionary<string, int>()) limits[key] = value;
        }
        return new ResolvedRule(setting.Rule, level, limits, available, fromPolicy);
    }

    private static IEnumerable<(SeoLevel?, IReadOnlyDictionary<string, int>?)> Matching(IEnumerable<RuleOverride> overrides, Func<RuleOverride, bool> match) =>
        overrides.Where(match).Select(o => (o.Level, o.Limits));
}
