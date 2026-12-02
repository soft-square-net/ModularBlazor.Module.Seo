using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Web.Policy;

/// <summary>GET /policy: the tenant's current policy (version 1 is the starter policy, saved when the module was activated). Any signed-in member.</summary>
public sealed class Get : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder policy) =>
        policy.MapGet("/", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_GetPolicy")
            .WithSummary("The tenant's current SEO policy: its rules, their levels and limits, and the publication profile.");

    private static async Task<Results<Ok<PolicyDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetPolicyQuery(), ct)).ToOkResult();
}
