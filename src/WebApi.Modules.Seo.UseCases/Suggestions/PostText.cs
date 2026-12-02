using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.Seo.Linking;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

/// <summary>
/// A Keyword value of the post's kind, and which suggestions it takes: <c>about</c>, <c>mentions</c> or <c>keywords</c>
/// (its schema.org property; any other Keyword value takes <c>keywords</c>).
/// </summary>
/// <param name="Key">The value's key (<c>keywords</c>).</param>
/// <param name="Fits">The fit it takes (<see cref="KeywordFits"/>).</param>
/// <param name="Multiple">It holds several concepts.</param>
public sealed record ConceptValue(string Key, string Fits, bool Multiple);

/// <summary>
/// What the cheap keyword sources read of a post in one language: the text readers get (the rendered page's body, so it
/// is the text the checks read), the concepts it already names, its section and the Keyword values of its kind.
/// </summary>
/// <param name="Paragraphs">The body's paragraphs and list items, in reading order.</param>
/// <param name="Named">The concepts the post's Keyword values name, each with the values naming it.</param>
/// <param name="Section">Its section (primary category), when Content says.</param>
public sealed record PostText(
    string PostId,
    int Version,
    string Culture,
    string PostKind,
    string? Section,
    string? Headline,
    string? Description,
    IReadOnlyList<string> Paragraphs,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Named,
    IReadOnlyList<ConceptValue> Values)
{
    public string? FirstParagraph => Paragraphs.Count > 0 ? Paragraphs[0] : null;

    /// <summary>The value a fit goes to: the value taking it, else the first value taking <c>keywords</c>, else the first; null when the kind has none.</summary>
    public ConceptValue? ValueFor(string fits) =>
        Values.FirstOrDefault(v => v.Fits == fits) ?? Values.FirstOrDefault(v => v.Fits == KeywordFits.Keywords) ?? Values.FirstOrDefault();

    /// <summary>The text of a checked post (the same page the rules read).</summary>
    public static PostText From(CheckContext context, IReadOnlyDictionary<string, IReadOnlyList<string>> named) => new(
        context.Post.Post.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), context.Post.Post.Version, context.Culture, context.PostKind,
        context.Post.Post.PrimaryCategoryId, context.Text(context.HeadlineKey), context.Text("description"),
        [.. context.Page.Body.Where(p => !p.IsBreak && p.Text.Length > 0).Select(p => p.Text)], named, ValuesOf(context.RootField));

    /// <summary>The Keyword values of a kind, in the field's order.</summary>
    public static IReadOnlyList<ConceptValue> ValuesOf(RenderField field) =>
        [.. field.Properties.Where(p => p.Kind == PropertyKind.Keyword).Select(p => new ConceptValue(p.Key, FitOf(p), p.Multiple))];

    private static string FitOf(RenderProperty p) => (p.SchemaProperty ?? p.Key) switch
    {
        KeywordFits.About => KeywordFits.About,
        KeywordFits.Mentions => KeywordFits.Mentions,
        _ => KeywordFits.Keywords
    };
}

/// <summary>Where a concept's labels were found in a post's text, and how often.</summary>
/// <param name="Body">Times in the body (the first paragraph included).</param>
/// <param name="Text">The words as first written in the post.</param>
public sealed record ConceptMatch(DirectoryConcept Concept, bool Headline, bool Description, bool FirstParagraph, int Body, string Text)
{
    /// <summary>
    /// How strongly the text names it, from 0 to 1 (design.md, "Text match": weighted by place, headline &gt; description &gt;
    /// first paragraph &gt; body, and by count): the headline 0.45, the description 0.15, the first paragraph 0.2, and each
    /// time in the body 0.08 (at most five times).
    /// </summary>
    public double Score => Math.Min(1, (Headline ? 0.45 : 0) + (Description ? 0.15 : 0) + (FirstParagraph ? 0.2 : 0) + 0.08 * Math.Min(Body, 5));

    /// <summary>The value it fits: <c>about</c> when in the headline and the first paragraph; a person, place or organization <c>mentions</c>; else <c>keywords</c>.</summary>
    public string Fits => Headline && FirstParagraph ? KeywordFits.About : ConceptTypes.IsEntity(Concept.Type) ? KeywordFits.Mentions : KeywordFits.Keywords;
}

/// <summary>
/// Finds the tenant's concepts in a post's text with the keyword linker's matching (<see cref="LabelIndex"/>): labels of
/// every language, whole words, Arabic proclitics, the longest label first.
/// </summary>
public static class ConceptMatcher
{
    public static IReadOnlyList<ConceptMatch> Find(PostText text, IReadOnlyList<DirectoryConcept> concepts)
    {
        if (concepts.Count == 0) return [];
        var index = new LabelIndex(concepts.SelectMany((c, i) => c.Labels.Append(c.Name).Distinct(StringComparer.Ordinal).Select(l => (i, l))), text.Culture);
        var found = new Dictionary<int, (bool Headline, bool Description, bool First, int Body, string Text)>();
        void Mark(string? piece, int place)
        {
            foreach (var (concept, words) in index.Find(piece))
            {
                var f = found.TryGetValue(concept, out var seen) ? seen : (Headline: false, Description: false, First: false, Body: 0, Text: words);
                found[concept] = place switch
                {
                    0 => f with { Headline = true },
                    1 => f with { Description = true },
                    2 => f with { First = true, Body = f.Body + 1 },
                    _ => f with { Body = f.Body + 1 }
                };
            }
        }
        Mark(text.Headline, 0);
        Mark(text.Description, 1);
        for (var i = 0; i < text.Paragraphs.Count; i++) Mark(text.Paragraphs[i], i == 0 ? 2 : 3);
        return [.. found.Select(f => new ConceptMatch(concepts[f.Key], f.Value.Headline, f.Value.Description, f.Value.First, f.Value.Body, f.Value.Text))
            .OrderByDescending(m => m.Score).ThenBy(m => m.Concept.Name, StringComparer.Ordinal)];
    }
}

/// <summary>The schema.org types that are people, places and organizations: they fit <c>mentions</c>.</summary>
public static class ConceptTypes
{
    private static readonly HashSet<string> Entities = new(StringComparer.OrdinalIgnoreCase)
    {
        "Person", "Place", "City", "Country", "State", "AdministrativeArea", "Continent", "Landform", "LandmarksOrHistoricalBuildings",
        "TouristAttraction", "Airport", "BodyOfWater", "Mountain", "CivicStructure", "StadiumOrArena", "Neighborhood",
        "Organization", "Corporation", "GovernmentOrganization", "NGO", "SportsTeam", "SportsOrganization", "EducationalOrganization",
        "CollegeOrUniversity", "PoliticalParty", "NewsMediaOrganization", "MedicalOrganization", "LocalBusiness", "PerformingGroup",
        "MusicGroup", "Consortium", "FundingScheme", "ResearchOrganization", "WorkersUnion", "LibrarySystem", "OnlineBusiness"
    };

    public static bool IsEntity(string? type) => type is { Length: > 0 } t && Entities.Contains(t.Trim());
}
