using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Web.Policy;

/// <summary>GET /policy/versions?page=&amp;pageSize=: the policy's saved versions, newest first (who, when, comment). Any signed-in member.</summary>
public sealed class ListVersions : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder policy) =>
        policy.MapGet("/versions", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_ListPolicyVersions")
            .WithSummary("The policy's saved versions, newest first.");

    private static async Task<Results<Ok<PolicyVersionPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        int page = 1, int pageSize = 20) =>
        (await sender.Send(new ListPolicyVersionsQuery(page, pageSize), ct)).ToOkResult();
}
