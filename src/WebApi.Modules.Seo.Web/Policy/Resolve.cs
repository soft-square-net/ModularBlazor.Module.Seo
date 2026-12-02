using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Web.Policy;

/// <summary>
/// GET /policy/resolve?postKind=&amp;language=: every rule's level and limits for posts of that kind in that language,
/// and the publication profile in that language. Any signed-in member.
/// </summary>
public sealed class Resolve : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder policy) =>
        policy.MapGet("/resolve", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_ResolvePolicy")
            .WithSummary("The current policy's rules for one post kind and language.");

    private static async Task<Results<Ok<ResolvedPolicyDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? postKind = null, string? language = null) =>
        (await sender.Send(new ResolvePolicyQuery(postKind, language), ct)).ToOkResult();
}
