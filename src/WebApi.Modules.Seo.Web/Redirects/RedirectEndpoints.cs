using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.Web.Redirects;

/// <summary>GET /redirects?search=&amp;page=&amp;pageSize=: the site's manual redirects, by old address. Any signed-in member.</summary>
public sealed class ListRedirects : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder redirects) =>
        redirects.MapGet("/", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_ListRedirects")
            .WithSummary("The site's manual redirects, by old address.");

    private static async Task<Results<Ok<RedirectPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? search = null, int page = 1, int pageSize = 50) =>
        (await sender.Send(new ListRedirectsQuery(search, page, pageSize), ct)).ToOkResult();
}

/// <summary>POST /redirects: adds a redirect (301, 302 or 410). Needs <c>seo.policy</c>; 409 when the old address already redirects.</summary>
public sealed class AddRedirect : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder redirects) =>
        redirects.MapPost("/", HandleAsync)
            .RequirePermission(SeoPermissions.Policy)
            .WithName("Seo_AddRedirect")
            .WithSummary("Add a manual redirect.");

    private static async Task<Results<Created<RedirectDto>, ProblemHttpResult>> HandleAsync(RedirectInput redirect, ISender sender, CancellationToken ct) =>
        (await sender.Send(new AddRedirectCommand(redirect), ct)).ToCreatedResult(r => $"/api/seo/redirects/{r.Id}");
}

/// <summary>PUT /redirects/{id}: changes a redirect, its old address included. Needs <c>seo.policy</c>.</summary>
public sealed class ChangeRedirect : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder redirects) =>
        redirects.MapPut("/{id:int}", HandleAsync)
            .RequirePermission(SeoPermissions.Policy)
            .WithName("Seo_ChangeRedirect")
            .WithSummary("Change a manual redirect.");

    private static async Task<Results<Ok<RedirectDto>, ProblemHttpResult>> HandleAsync(int id, RedirectInput redirect, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ChangeRedirectCommand(id, redirect), ct)).ToOkResult();
}

/// <summary>DELETE /redirects/{id}: removes a redirect. Needs <c>seo.policy</c>.</summary>
public sealed class RemoveRedirect : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder redirects) =>
        redirects.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(SeoPermissions.Policy)
            .WithName("Seo_RemoveRedirect")
            .WithSummary("Remove a manual redirect.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RemoveRedirectCommand(id), ct)).ToNoContentResult();
}
