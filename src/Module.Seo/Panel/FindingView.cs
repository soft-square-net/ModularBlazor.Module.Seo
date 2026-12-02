using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>One check result as the panel lists it.</summary>
/// <param name="Rule">The rule's key (<c>title-width</c>).</param>
/// <param name="Level"><see cref="SeoLevel.Blocks"/> or <see cref="SeoLevel.Warning"/>.</param>
/// <param name="Message">What is wrong, in the language the API answered in.</param>
/// <param name="Fix">How to fix it, when the rule says.</param>
/// <param name="Location">Where it is, for "go to"; null when the result names no place.</param>
/// <param name="Measure">What was measured against which limit, when the rule measured something.</param>
public sealed record FindingView(string Rule, SeoLevel Level, string Message, string? Fix, SeoLocation? Location, CheckMeasureDto? Measure)
{
    public bool Blocks => Level == SeoLevel.Blocks;

    /// <summary>The style of its level (the same classes the policy page uses).</summary>
    public string LevelClass => Blocks ? "seo-level-blocks" : "seo-level-warning";

    /// <summary>The English name of its level (a key of i18n/ar.json).</summary>
    public string LevelText => Blocks ? "Blocks publishing" : "Warning";

    /// <summary>The English name of the place "go to" moves to, or null when there is none.</summary>
    public string? PlaceLabel => Location?.Property is { } property
        ? Location.Content is null ? SeoKeys.Label(property) : "In a block"
        : Location?.Content is not null ? "In a block" : null;
}

/// <summary>The results of one check, as the panel shows them.</summary>
public sealed record CheckSummary(
    IReadOnlyList<FindingView> Findings,
    bool Passed,
    int Blocking,
    int Warnings,
    int PolicyVersion,
    int CheckedVersion,
    string Culture,
    IReadOnlyList<string> NotChecked,
    DateTimeOffset CheckedAt)
{
    /// <summary>
    /// Maps the answer of <c>POST /api/seo/check</c>: findings at "blocks" first, the others in the order the API sent them
    /// (the rule catalog's), each with its place. A level other than warning or blocks (a rule set to off is never sent) is
    /// read as a warning.
    /// </summary>
    public static CheckSummary From(CheckResultDto result)
    {
        var findings = result.Findings
            .Select((f, i) => (View: Map(f), Index: i))
            .OrderBy(x => x.View.Blocks ? 0 : 1)
            .ThenBy(x => x.Index)
            .Select(x => x.View)
            .ToList();
        return new CheckSummary(findings, result.Passed, findings.Count(f => f.Blocks), findings.Count(f => !f.Blocks),
            result.PolicyVersion, result.Post.Version, result.Post.Culture, result.NotChecked, result.CheckedAt);
    }

    public static FindingView Map(CheckFindingDto finding)
    {
        var where = finding.Where;
        var location = where is null || (string.IsNullOrWhiteSpace(where.Property) && string.IsNullOrWhiteSpace(where.Content))
            ? null
            : new SeoLocation(Blank(where.Property), Blank(where.Content));
        var level = finding.Level == SeoLevel.Blocks ? SeoLevel.Blocks : SeoLevel.Warning;
        return new FindingView(finding.Rule, level, finding.Message, Blank(finding.Fix), location, finding.Measure);
    }

    /// <summary>The findings about one of the post's values (the panel marks that field).</summary>
    public IEnumerable<FindingView> About(string key) =>
        Findings.Where(f => f.Location is { Content: null } l && l.Property == key);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
