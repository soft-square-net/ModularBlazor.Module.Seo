using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

/// <summary>A tenant's concept as the suggestions match it: its id, shown name, schema.org type and every visible label.</summary>
/// <param name="Id">Keywords' id, as text.</param>
/// <param name="Name">Its shown name (the preferred label).</param>
/// <param name="Type">Its schema.org type (<c>Person</c>, <c>City</c>, <c>Thing</c>).</param>
/// <param name="Labels">Its visible labels in every language (the name included; hidden labels left out).</param>
public sealed record DirectoryConcept(string Id, string Name, string? Type, IReadOnlyList<string> Labels);

/// <summary>
/// Every active concept of the tenant, for the text match and the "a strong match left out" rule (Keywords'
/// <c>GET /api/keywords/concepts</c>, page by page, as the caller; kept a few minutes per tenant). Null when Keywords can
/// not be asked: no text match, and the rule notes it could not look.
/// </summary>
public interface IConceptDirectory
{
    Task<IReadOnlyList<DirectoryConcept>?> ConceptsAsync(CancellationToken ct);
}

/// <summary>The stored suggestions and the dismissals (Infrastructure). Changes are staged; <see cref="SaveAsync"/> writes them.</summary>
public interface ISuggestionStore
{
    /// <summary>The row of a post's language for reasons in <paramref name="language"/> (tracked), or null.</summary>
    Task<StoredSuggestions?> StoredAsync(int postId, string culture, string language, CancellationToken ct);

    void Add(StoredSuggestions stored);

    Task<IReadOnlyList<DismissedSuggestion>> DismissedAsync(int postId, CancellationToken ct);

    void Add(DismissedSuggestion dismissed);

    void Remove(DismissedSuggestion dismissed);

    Task SaveAsync(CancellationToken ct);
}
