using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Web.Policy;

/// <summary>GET /policy/versions/{version}: one saved version as it was saved (0: the starter policy). Any signed-in member.</summary>
public sealed class GetVersion : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder policy) =>
        policy.MapGet("/versions/{version:int}", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_GetPolicyVersion")
            .WithSummary("One saved version of the policy.");

    private static async Task<Results<Ok<PolicyDto>, ProblemHttpResult>> HandleAsync(int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetPolicyVersionQuery(version), ct)).ToOkResult();
}
