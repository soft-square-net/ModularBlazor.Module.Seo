using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

/// <summary>
/// One source's answer, as kept (<c>suggestions.answers</c>): the module and key declaring it, its suggestions, or why it
/// did not answer.
/// </summary>
public sealed record SourceAnswer(string Module, string Key, IReadOnlyList<KeywordSuggestion>? Suggestions, string? Problem = null)
{
    public bool Answered => Suggestions is not null;
}

/// <summary>
/// One merged suggestion, as the SEO panel and the Keyword picker show it (wave 8a's "Suggested" chips).
/// </summary>
/// <param name="ConceptId">The tenant's concept; null for a new name (<see cref="IsNew"/>), which Keywords can create.</param>
/// <param name="Name">The concept's name, or the new name.</param>
/// <param name="Type">Its schema.org type, when known (a new name's is the source's guess).</param>
/// <param name="Score">0 to 1: the sources' scores combined (<see cref="SuggestionMerger.Combine"/>).</param>
/// <param name="Reasons">Every source's reasons, in the caller's language, strongest source first.</param>
/// <param name="Fits">The values it fits (<c>about</c>, <c>mentions</c>, <c>keywords</c>), best first.</param>
/// <param name="Value">The key of the post's Keyword value it goes in (its first fit's value); null when the kind has none.</param>
/// <param name="Sources">The keys of the sources suggesting it (<c>seo.text</c>, <c>seo.together</c>, <c>seo.section</c>, <c>ai</c>).</param>
/// <param name="Key">What dismisses it: the concept id, or <c>name:</c> and the new name.</param>
public sealed record SuggestionDto(
    string? ConceptId,
    string Name,
    string? Type,
    double Score,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> Fits,
    string? Value,
    IReadOnlyList<string> Sources,
    string Key)
{
    public bool IsNew => ConceptId is null;
}

/// <summary>
/// Merges and ranks the sources' answers (design.md, "Merging and ranking"):
/// <list type="bullet">
/// <item>the same concept from several sources is one suggestion, with every reason and a higher score
/// (<see cref="Combine"/>); a new name is one suggestion however it is written (case, spaces), and a new name that is an
/// existing concept's name joins that concept;</item>
/// <item>concepts already on the post, and what the editor dismissed on it, are left out;</item>
/// <item>at most <see cref="MaxShown"/>, best first (score, then name).</item>
/// </list>
/// </summary>
public static class SuggestionMerger
{
    public const int MaxShown = 12;

    public static IReadOnlyList<SuggestionDto> Merge(IEnumerable<SourceAnswer> answers, IReadOnlySet<string> chosen, IReadOnlySet<string> dismissed,
        Func<string, string?>? valueFor = null, int max = MaxShown)
    {
        var all = answers.Where(a => a.Answered)
            .SelectMany(a => a.Suggestions!.Where(s => s is not null && s.IsValid()).Select(s => (Source: a.Key, Suggestion: s)))
            .ToList();
        // A new name that is a concept's name (as another source saw it) is that concept.
        var conceptByName = all.Where(x => x.Suggestion.ConceptId is { Length: > 0 } && x.Suggestion.Name is { Length: > 0 })
            .GroupBy(x => DismissedSuggestion.KeyOfName(x.Suggestion.Name!), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Suggestion.ConceptId!.Trim(), StringComparer.Ordinal);
        string KeyOf(KeywordSuggestion s) =>
            s.ConceptId is { Length: > 0 } id ? id.Trim()
            : conceptByName.GetValueOrDefault(DismissedSuggestion.KeyOfName(s.Name!)) ?? DismissedSuggestion.KeyOfName(s.Name!);

        var merged = new List<SuggestionDto>();
        foreach (var group in all.GroupBy(x => KeyOf(x.Suggestion), StringComparer.Ordinal))
        {
            var key = group.Key;
            if (chosen.Contains(key) || dismissed.Contains(key)) continue;
            var ranked = group.OrderByDescending(x => x.Suggestion.Score).ThenBy(x => x.Source, StringComparer.Ordinal).ToList();
            var concept = ranked.Select(x => x.Suggestion.ConceptId).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim();
            if (concept is null && dismissed.Contains(DismissedSuggestion.KeyOfName(ranked[0].Suggestion.Name!))) continue;
            var name = ranked.Select(x => x.Suggestion.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))?.Trim() ?? concept!;
            var fits = ranked.SelectMany(x => x.Suggestion.Fits ?? []).Where(KeywordFits.All.Contains).Distinct(StringComparer.Ordinal).ToList();
            if (fits.Count == 0) fits.Add(KeywordFits.Keywords);
            merged.Add(new SuggestionDto(concept, name, ranked.Select(x => x.Suggestion.Type).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)),
                Combine(ranked.Select(x => x.Suggestion.Score)),
                [.. ranked.SelectMany(x => x.Suggestion.Reasons ?? []).Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.Ordinal)],
                fits, valueFor?.Invoke(fits[0]), [.. ranked.Select(x => x.Source).Distinct(StringComparer.Ordinal)], concept ?? key));
        }
        return [.. merged.OrderByDescending(s => s.Score).ThenBy(s => s.Name, StringComparer.CurrentCulture).Take(max)];
    }

    /// <summary>
    /// Several sources' scores as one: 1 − ∏(1 − score). Two sources agreeing score higher than either alone, and the
    /// result stays at most 1. Rounded to three places.
    /// </summary>
    public static double Combine(IEnumerable<double> scores) =>
        Math.Round(1 - scores.Aggregate(1.0, (left, s) => left * (1 - Math.Clamp(s, 0, 1))), 3);
}
