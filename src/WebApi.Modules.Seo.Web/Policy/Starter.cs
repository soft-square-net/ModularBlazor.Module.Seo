using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Web.Policy;

/// <summary>GET /policy/starter: the starter policy as this release ships it, to start again from it. Any signed-in member.</summary>
public sealed class Starter : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder policy) =>
        policy.MapGet("/starter", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_GetStarterPolicy")
            .WithSummary("The starter SEO policy, as it is today.");

    private static async Task<Results<Ok<PolicyDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetStarterPolicyQuery(), ct)).ToOkResult();
}
