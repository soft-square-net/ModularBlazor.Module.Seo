using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>
/// Gives a tenant whose policy was seeded before wave 3a the starter limits per language
/// (<see cref="RuleCatalog.StarterLanguageLimits"/>: Arabic descriptions of 60–200 characters), saved as the policy's
/// next version by <see cref="SeoPolicy.StarterActor"/> with <see cref="Comment"/>, and announced like any save. Runs
/// when the module is activated for a tenant, after <see cref="StarterPolicySeeder"/>.
/// <para>It keeps what the tenant set: a limit their override for the language already has is left as it is, and only
/// the missing ones are added (a rule the policy leaves out is left out). It runs once per tenant: not when the policy's
/// version 1 already had the limits (seeded after 3a), not after it saved its version, and not when there is nothing
/// to add, so removing the override later is the tenant's choice and stays.</para>
/// </summary>
public sealed class StarterPolicyUpgrader(IRepository<SeoPolicy> policies, IPolicyHistory history, IRuleCatalog catalog,
    IIntegrationEvents events, TimeProvider clock)
{
    public const string Comment = "The starter limits per language (Arabic descriptions)";

    /// <summary>The version it saved, or null when there was nothing to do.</summary>
    public async Task<int?> UpgradeAsync(CancellationToken ct)
    {
        var policy = await policies.FirstOrDefaultAsync(new CurrentPolicySpec(), ct);
        if (policy is null) return null;
        if (await history.HasVersionAsync(SeoPolicy.StarterActor, Comment, ct)) return null;
        if (await history.GetAsync(1, ct) is { } first && Missing(first.Policy).Count == 0) return null;

        var current = policy.Read();
        var missing = Missing(current);
        if (missing.Count == 0) return null;

        var upgraded = current with { Rules = [.. current.Rules.Select(r => missing.TryGetValue(r.Rule, out var add) ? Add(r, add) : r)] };
        var now = clock.GetUtcNow();
        var saved = policy.Save(policy.Version, upgraded, catalog.Find, SeoPolicy.StarterActor, now, Comment);
        events.Publish(SeoEvents.PolicyChanged,
            new PolicyChanged(saved.Number, SeoPolicy.StarterActor, now, [.. current.Profiles.Keys.Order(StringComparer.Ordinal)]),
            SeoEvents.PolicySubject);
        await policies.UpdateAsync(policy, ct);
        return saved.Number;
    }

    /// <summary>Per rule the policy has, per language: the starter limits its language override does not set.</summary>
    internal static Dictionary<string, Dictionary<string, Dictionary<string, int>>> Missing(PolicyDocument policy)
    {
        var missing = new Dictionary<string, Dictionary<string, Dictionary<string, int>>>(StringComparer.Ordinal);
        foreach (var (rule, languages) in RuleCatalog.StarterLanguageLimits)
        {
            if (policy.Rules.FirstOrDefault(r => r.Rule == rule) is not { } setting) continue;
            foreach (var (language, limits) in languages)
            {
                var set = LanguageOverride(setting, language)?.Limits;
                var add = limits.Where(l => set is null || !set.ContainsKey(l.Key)).ToDictionary(l => l.Key, l => l.Value, StringComparer.Ordinal);
                if (add.Count == 0) continue;
                (missing.TryGetValue(rule, out var byLanguage) ? byLanguage : missing[rule] = new(StringComparer.OrdinalIgnoreCase))[language] = add;
            }
        }
        return missing;
    }

    private static RuleOverride? LanguageOverride(RuleSetting setting, string language) =>
        setting.Overrides?.FirstOrDefault(o => o.PostKind is null && string.Equals(o.Language, language, StringComparison.OrdinalIgnoreCase));

    private static RuleSetting Add(RuleSetting setting, Dictionary<string, Dictionary<string, int>> languages)
    {
        var overrides = (setting.Overrides ?? []).ToList();
        foreach (var (language, add) in languages)
        {
            var existing = LanguageOverride(setting, language);
            if (existing is null)
            {
                overrides.Add(new RuleOverride(Language: language, Limits: add));
                continue;
            }
            var merged = new Dictionary<string, int>(existing.Limits ?? new Dictionary<string, int>(), StringComparer.Ordinal);
            foreach (var (key, value) in add) merged[key] = value;
            overrides[overrides.IndexOf(existing)] = existing with { Limits = merged };
        }
        return setting with { Overrides = overrides };
    }
}
