using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.Web.Rules;

/// <summary>GET /rules: the rules that exist, with their starter levels and the limits they take. Any signed-in member.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder rules) =>
        rules.MapGet("/", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_ListRules")
            .WithSummary("The rules that exist (built-in and added by other modules).");

    private static async Task<Results<Ok<IReadOnlyList<RuleDefinition>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListRulesQuery(), ct)).ToOkResult();
}
