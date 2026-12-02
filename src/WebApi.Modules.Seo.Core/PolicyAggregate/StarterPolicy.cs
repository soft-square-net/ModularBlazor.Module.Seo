namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>
/// The policy a tenant starts with (page-rules.md, "Starter policy"): only a missing alternative text, headline or
/// description, and a lead image under Google's minimum, block publishing; everything else is a warning. The thin
/// content minimum is set per post kind. The publication profile starts empty.
/// </summary>
public static class StarterPolicy
{
    public static PolicyDocument Create(IEnumerable<RuleDefinition>? rules = null) =>
        new([.. (rules ?? RuleCatalog.BuiltIn).Select(Setting)], new Dictionary<string, PublicationProfile>());

    /// <summary>A rule at its starter level and limits, with the starter overrides it has.</summary>
    public static RuleSetting Setting(RuleDefinition rule)
    {
        var limits = rule.Limits.ToDictionary(l => l.Key, l => l.Starter);
        IReadOnlyList<RuleOverride>? overrides = rule.Key == "body-min-words"
            ? [.. RuleCatalog.StarterMinimumWords.Select(k => new RuleOverride(PostKind: k.Key, Limits: new Dictionary<string, int> { ["words"] = k.Value }))]
            : null;
        return new RuleSetting(rule.Key, rule.StarterLevel, limits.Count == 0 ? null : limits, overrides);
    }
}
