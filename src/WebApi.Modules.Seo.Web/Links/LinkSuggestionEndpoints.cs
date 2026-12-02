using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.Web.Links;

/// <summary>
/// GET /links/suggest?post=&amp;text=&amp;concept=&amp;culture=&amp;limit=: the published posts "Link to…" lists while writing:
/// cornerstones first, then posts sharing more of the concepts, a title with the selected words, the newest. Any
/// signed-in member (published posts only).
/// </summary>
public sealed class SuggestLinks : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder links) =>
        links.MapGet("/suggest", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_SuggestLinks")
            .WithSummary("Posts to link to from a post: cornerstones first, then shared concepts, title match, newest.");

    private static async Task<Results<Ok<IReadOnlyList<LinkSuggestionDto>>, ProblemHttpResult>> HandleAsync(int? post, string? text, string[]? concept,
        string? culture, int? limit, ISender sender, CancellationToken ct) =>
        (await sender.Send(new LinkSuggestionsQuery(post, text, concept ?? [], culture, limit ?? LinkSuggestionsQuery.DefaultLimit), ct)).ToOkResult();
}

/// <summary>
/// GET /reports/orphans?page=&amp;pageSize=&amp;culture=: published posts no other post links to, newest first, each with
/// posts that could link to it. Needs <c>seo.reports</c>.
/// </summary>
public sealed class Orphans : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder reports) =>
        reports.MapGet("/orphans", HandleAsync)
            .RequirePermission(SeoPermissions.Reports)
            .WithName("Seo_OrphanReport")
            .WithSummary("Published posts nothing links to, newest first, with posts that could link to each.");

    private static async Task<Results<Ok<OrphanReportDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct, int page = 1,
        int pageSize = 20, string? culture = null) =>
        (await sender.Send(new OrphanReportQuery(page, pageSize, culture), ct)).ToOkResult();
}
