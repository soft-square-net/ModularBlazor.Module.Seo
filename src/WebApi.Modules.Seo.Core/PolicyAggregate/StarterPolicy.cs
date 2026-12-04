namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>
/// The policy a tenant starts with (page-rules.md, "Starter policy"): only a missing alternative text, headline or
/// description, and a lead image under Google's minimum, block publishing; everything else is a warning. The thin
/// content minimum is set per post kind, the description's length per language (Arabic is drawn narrower). The publication profile starts empty; keyword links start with <see cref="LinkingSettings.Starter"/>, the site with <see cref="SiteSettings.Starter"/> and <see cref="PublicationSettings.Starter"/> (no AMP).
/// </summary>
public static class StarterPolicy
{
    public static PolicyDocument Create(IEnumerable<RuleDefinition>? rules = null) =>
        new([.. (rules ?? RuleCatalog.BuiltIn).Select(Setting)], new Dictionary<string, PublicationProfile>(), LinkingSettings.Starter,
            SiteSettings.Starter, PublicationSettings.Starter);

    /// <summary>A rule at its starter level and limits, with the starter overrides it has.</summary>
    public static RuleSetting Setting(RuleDefinition rule)
    {
        var limits = rule.Limits.ToDictionary(l => l.Key, l => l.Starter);
        List<RuleOverride> overrides = [];
        if (rule.Key == "body-min-words")
            overrides.AddRange(RuleCatalog.StarterMinimumWords.Select(k => new RuleOverride(PostKind: k.Key, Limits: new Dictionary<string, int> { ["words"] = k.Value })));
        if (RuleCatalog.StarterLanguageLimits.GetValueOrDefault(rule.Key) is { } languages)
            overrides.AddRange(languages.Select(l => new RuleOverride(Language: l.Key, Limits: l.Value)));
        return new RuleSetting(rule.Key, rule.StarterLevel, limits.Count == 0 ? null : limits, overrides.Count == 0 ? null : overrides);
    }
}
