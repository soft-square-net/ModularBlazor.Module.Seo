namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// The answer of <c>POST /api/seo/check</c> (design.md, "Checks"): the policy version used, the post version and language
/// checked, whether it may be published, and every finding.
/// </summary>
/// <param name="PolicyVersion">The policy version whose levels and limits were used (0: the unsaved starter policy).</param>
/// <param name="Post">The post, version and language that were checked.</param>
/// <param name="Passed">No finding blocks publishing.</param>
/// <param name="Findings">What the rules found, blocks first, then in the order of the rule catalog.</param>
/// <param name="NotChecked">Rules the policy turns on that no check measures yet (or whose data did not come): skipped.</param>
/// <param name="Notes">What the check could not see (Storage did not answer for an image, ...), in English, for support.</param>
/// <param name="CheckedAt">When it was checked (a stored answer keeps its time).</param>
public sealed record CheckResultDto(
    int PolicyVersion,
    CheckedPostDto Post,
    bool Passed,
    IReadOnlyList<CheckFindingDto> Findings,
    IReadOnlyList<string> NotChecked,
    IReadOnlyList<string> Notes,
    DateTimeOffset CheckedAt)
{
    /// <summary>The displays the page was rendered with: <c>published</c>, or <c>draft</c> when the studio asked for its drafts.</summary>
    public string Displays { get; init; } = "published";

    /// <summary>The keyword links the render added (Seo.Linking), in page order: what the reader's page will link.</summary>
    public IReadOnlyList<CheckKeywordLinkDto> KeywordLinks { get; init; } = [];
}

/// <summary>A keyword link the check's render added: the concept, where it points, the words it wraps, and whether it leaves the site (<c>sameAs</c>).</summary>
public sealed record CheckKeywordLinkDto(string ConceptId, string Href, string Text, bool External);

/// <summary>The post as checked: its id, version, the language of the page, and its kind.</summary>
public sealed record CheckedPostDto(string Id, int Version, string Culture, string Kind);

/// <summary>One thing a rule found.</summary>
/// <param name="Rule">The rule's key (<c>title-width</c>).</param>
/// <param name="Level"><c>warning</c> or <c>blocks</c> (a rule set to <c>off</c> is not run).</param>
/// <param name="Message">What is wrong, in the caller's language (English or Arabic).</param>
/// <param name="Fix">How to fix it, when the rule can say.</param>
/// <param name="Where">Where in the post: a nested content's id, a value's key, the language.</param>
/// <param name="Measure">What was measured against which limit, for the panel's own wording.</param>
public sealed record CheckFindingDto(string Rule, SeoLevel Level, string Message, string? Fix, CheckWhereDto Where, CheckMeasureDto? Measure = null);

/// <summary>Where a finding is; every part but the language is optional.</summary>
/// <param name="Content">A block's or nested content's node id; null for the post itself.</param>
/// <param name="Property">The value's key (<c>headline</c>, <c>imageAlt</c>, <c>body</c>).</param>
/// <param name="Culture">The language it was found in.</param>
public sealed record CheckWhereDto(string? Content, string? Property, string Culture);

/// <summary>A measurement: the value found, the limit it broke, and the unit (<c>pixels</c>, <c>characters</c>, <c>words</c>).</summary>
public sealed record CheckMeasureDto(int Value, int Limit, string Unit);
