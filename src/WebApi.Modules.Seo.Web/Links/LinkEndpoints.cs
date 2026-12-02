using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.Web.Links;

/// <summary>
/// GET /links/{postId}: what the link graph knows of a published post: the links on its pages (with the posts they
/// reach) and the links to it from other posts. Any signed-in member (published posts only).
/// </summary>
public sealed class GetPostLinks : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder links) =>
        links.MapGet("/{postId:int}", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_GetPostLinks")
            .WithSummary("The link graph of a published post: its links and the links to it.");

    private static async Task<Results<Ok<PostLinksDto>, ProblemHttpResult>> HandleAsync(int postId, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetPostLinksQuery(postId), ct)).ToOkResult();
}

/// <summary>
/// GET /related?post=&amp;concept=&amp;pinned=&amp;hidden=&amp;section=&amp;limit=&amp;culture=: the related posts of a post's
/// page (the <c>seo.related</c> display node asks it): the pinned posts, never the hidden ones or the post itself, then
/// published posts sharing its concepts. Anonymous, like the post pages it fills (published posts only); the tenant
/// comes from the host name or <c>X-Tenant</c>.
/// </summary>
public sealed class GetRelated : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder related) =>
        related.MapGet("/", HandleAsync)
            .AllowAnonymous()
            .WithName("Seo_GetRelatedPosts")
            .WithSummary("The related posts of a post's page: pinned, then posts sharing its concepts.");

    private static async Task<Results<Ok<IReadOnlyList<RelatedPost>>, ProblemHttpResult>> HandleAsync(string? post, string[]? concept, string[]? pinned,
        string[]? hidden, string? section, int? limit, string? culture, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetRelatedPostsQuery(new RelatedPostsQuery(post, concept ?? [], pinned ?? [], hidden ?? [], section,
            limit ?? RelatedPostsQuery.DefaultLimit, culture)), ct)).ToOkResult();
}

/// <summary>GET /cornerstones?concept=: the tenant's cornerstone posts (for one concept when named). Any signed-in member.</summary>
public sealed class ListCornerstones : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder cornerstones) =>
        cornerstones.MapGet("/", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_ListCornerstones")
            .WithSummary("The cornerstone posts, for one concept when it is named.");

    private static async Task<Results<Ok<IReadOnlyList<CornerstoneDto>>, ProblemHttpResult>> HandleAsync(string? concept, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListCornerstonesQuery(concept), ct)).ToOkResult();
}

/// <summary>PUT /cornerstones/{postId}: marks a published post as a cornerstone, with an optional note. Needs <c>seo.cornerstones</c>.</summary>
public sealed class MarkCornerstone : IEndpoint
{
    /// <summary>The request body: why it is the cornerstone (optional).</summary>
    public sealed record CornerstoneMark(string? Note);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder cornerstones) =>
        cornerstones.MapPut("/{postId:int}", HandleAsync)
            .RequirePermission(SeoPermissions.Cornerstones)
            .WithName("Seo_MarkCornerstone")
            .WithSummary("Mark a published post as a cornerstone.");

    private static async Task<Results<Ok<CornerstoneDto>, ProblemHttpResult>> HandleAsync(int postId, CornerstoneMark? mark, ISender sender, CancellationToken ct) =>
        (await sender.Send(new MarkCornerstoneCommand(postId, mark?.Note), ct)).ToOkResult();
}

/// <summary>DELETE /cornerstones/{postId}: unmarks a cornerstone. Needs <c>seo.cornerstones</c>.</summary>
public sealed class UnmarkCornerstone : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder cornerstones) =>
        cornerstones.MapDelete("/{postId:int}", HandleAsync)
            .RequirePermission(SeoPermissions.Cornerstones)
            .WithName("Seo_UnmarkCornerstone")
            .WithSummary("Unmark a cornerstone post.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int postId, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UnmarkCornerstoneCommand(postId), ct)).ToNoContentResult();
}
