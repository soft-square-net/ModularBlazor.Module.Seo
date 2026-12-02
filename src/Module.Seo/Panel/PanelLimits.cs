using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The limits the previews and counters use, from the policy resolved for the post's kind and language
/// (<c>GET /api/seo/policy/resolve</c>), so they say what the checks will say. A rule that is off, or a limit the policy
/// does not set, falls back to the starter policy's number (the previews still need a width to cut at).
/// </summary>
public sealed record PanelLimits(
    int TitlePixels = 580,
    int DescriptionPixels = 920,
    int DescriptionMinChars = 50,
    int DescriptionMaxChars = 160,
    int OgTitleChars = 90,
    int OgDescriptionChars = 200,
    int XTitleChars = 70,
    int XDescriptionChars = 200)
{
    /// <summary>The starter policy's limits (the starter description limits are English's).</summary>
    public static PanelLimits Starter { get; } = new();

    /// <summary>The starter description limits for Arabic (checks.md, "Built-in rules"): 60 to 200 characters.</summary>
    public static PanelLimits StarterFor(string? language) =>
        IsArabic(language) ? Starter with { DescriptionMinChars = 60, DescriptionMaxChars = 200 } : Starter;

    public static PanelLimits From(ResolvedPolicyDto? policy, string? language)
    {
        var starter = StarterFor(language);
        if (policy is null) return starter;
        int Limit(string rule, string key, int fallback)
        {
            var found = policy.Rules.FirstOrDefault(r => r.Rule == rule);
            return found?.Limits is { } limits && limits.TryGetValue(key, out var value) && value > 0 ? value : fallback;
        }
        return new PanelLimits(
            Limit("title-width", "maxPixels", starter.TitlePixels),
            Limit("description-length", "maxPixels", starter.DescriptionPixels),
            Limit("description-length", "minChars", starter.DescriptionMinChars),
            Limit("description-length", "maxChars", starter.DescriptionMaxChars),
            Limit("og-set", "maxTitleChars", starter.OgTitleChars),
            Limit("og-set", "maxDescriptionChars", starter.OgDescriptionChars),
            Limit("x-set", "maxTitleChars", starter.XTitleChars),
            Limit("x-set", "maxDescriptionChars", starter.XDescriptionChars));
    }

    public static bool IsArabic(string? language) =>
        language is not null && (language.Equals("ar", StringComparison.OrdinalIgnoreCase)
                                 || language.StartsWith("ar-", StringComparison.OrdinalIgnoreCase));
}
