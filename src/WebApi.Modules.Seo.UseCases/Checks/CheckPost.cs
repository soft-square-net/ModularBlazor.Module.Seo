using System.Globalization;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Contracts.Publishing;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// Check a post (<c>POST /api/seo/check</c>): one language of its working copy, against the current policy. The caller
/// must be able to read the post (Content decides; 404 otherwise).
/// </summary>
/// <param name="PostId">Content's id of the post.</param>
/// <param name="Version">The version the caller has open; the current version is checked, and a note says when they differ.</param>
/// <param name="Culture">The language to check; null: the post's original language.</param>
/// <param name="Displays"><c>published</c> (the default) or <c>draft</c>: the studio's check renders with the display
/// drafts, so a design change shows before it is published.</param>
public sealed record CheckPostCommand(string PostId, int? Version, string? Culture, string? Displays = null) : ICommand<Result<CheckResultDto>>;

public sealed class CheckPostHandler(PostChecker checker) : ICommandHandler<CheckPostCommand, Result<CheckResultDto>>
{
    public async ValueTask<Result<CheckResultDto>> Handle(CheckPostCommand command, CancellationToken ct) =>
        await checker.CheckAsync(command.PostId, command.Version, command.Culture, ct, command.Displays);
}

/// <summary>
/// Module.Seo's publish check (the platform's <see cref="IPublishCheck"/>, declared in the manifest as <c>seo</c>):
/// Content asks it before publishing a post version, with the languages being published (none: all). It answers every
/// finding of every language; a rule at <c>blocks</c> stops publishing until it is fixed, or the desk overrides it
/// (<c>content.publish-override</c>, Content's).
/// <para>
/// When the post can't be read or rendered (Content or DynamicFields down, no field), it throws a
/// <see cref="ProviderProblemException"/> saying why, in the caller's language: the platform then reports the check as
/// not answering with that reason, and publishing waits (or is overridden), never goes through unchecked.
/// </para>
/// </summary>
public sealed class SeoPublishCheck(PostChecker checker) : IPublishCheck
{
    public const string ProviderKey = "seo";

    public string Key => ProviderKey;

    public async Task<PublishCheckResult> CheckAsync(PublishCheckRequest request, CancellationToken ct)
    {
        var results = await checker.CheckAllAsync(request.PostId, request.Version, request.Cultures, ct);
        if (results.Status == ResultStatus.Invalid)
        {
            // A legacy post (no kind to render with): nothing of SEO's to check; a language without a translation: none to check.
            return PublishCheckResult.Pass;
        }
        if (!results.IsSuccess)
            throw new ProviderProblemException(SeoCheckProblems.Reason(results.Errors),
                new InvalidOperationException($"The SEO check could not check post {request.PostId}: {string.Join("; ", results.Errors)}"));

        return new PublishCheckResult([.. results.Value.SelectMany(r => r.Findings).Select(f =>
            new PublishFinding(f.Rule, f.Level == SeoLevel.Blocks ? PublishCheckLevel.Blocks : PublishCheckLevel.Warning, f.Message)
            {
                Fix = f.Fix,
                Where = new PublishFindingWhere(f.Where.Content, f.Where.Property, f.Where.Culture)
            })]);
    }
}

/// <summary>
/// Why the SEO check could not run, as the desk reads it (<see cref="Texts"/>: English is the key, Arabic in
/// <c>i18n/ar.json</c>). No hosts, URLs or exception text: the details are in the server log.
/// </summary>
public static class SeoCheckProblems
{
    public const string ContentDown = "Content could not be reached to read the post.";
    public const string DynamicFieldsDown = "DynamicFields could not be reached to render the post.";
    public const string NoField = "DynamicFields has no field to render the post with.";
    public const string Unknown = "The SEO check could not read or render the post.";

    /// <summary>Every text this class names (the i18n test checks each has its Arabic).</summary>
    public static IReadOnlyList<string> All { get; } = [ContentDown, DynamicFieldsDown, NoField, Unknown];

    private const string NoFieldPrefix = "DynamicFields gave no field ";
    private const string NoFieldSuffix = " to render the post with.";
    internal const string NoFieldDetailText = "DynamicFields gave no field {0} version {1} to render the post with.";

    /// <summary>The check API's error when DynamicFields has no field for the post (names the field, for support).</summary>
    public static string NoFieldDetail(string field, int version) => string.Format(CultureInfo.InvariantCulture, NoFieldDetailText, field, version);

    /// <summary>
    /// One of the check's errors in the caller's language, for the API's problem details. The errors stay English in the
    /// <see cref="Result"/> (so <see cref="Reason"/> can tell them apart); the missing field keeps its name and version.
    /// </summary>
    public static string Localize(string error)
    {
        if (error.StartsWith(NoFieldPrefix, StringComparison.Ordinal) && error.EndsWith(NoFieldSuffix, StringComparison.Ordinal)
            && error[NoFieldPrefix.Length..^NoFieldSuffix.Length].Split(" version ") is [var field, var version])
            return Texts.T(NoFieldDetailText, field, version);
        return Texts.T(error);
    }

    /// <summary>The reason for the desk: the known problems in the caller's language, otherwise a general one.</summary>
    public static string Reason(IEnumerable<string> errors)
    {
        var known = errors.Select(e => e.StartsWith(NoFieldPrefix, StringComparison.Ordinal) ? NoField : e)
            .Where(e => All.Contains(e)).Distinct().Select(Texts.T).ToList();
        return known.Count > 0 ? string.Join(" ", known) : Texts.T(Unknown);
    }
}
