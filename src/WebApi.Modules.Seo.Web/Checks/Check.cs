using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.Web.Checks;

/// <summary>
/// POST /check: check one language of a post against the current policy. Module.Seo reads the post from Content as the
/// caller (404 when they may not read it), renders its page with DynamicFields' displays, and answers every finding.
/// 400 for a post without a DynamicFields kind or a language it has no translation into; 503 when Content or
/// DynamicFields does not answer.
/// </summary>
public sealed class Check : IEndpoint
{
    /// <summary>The request body: the post's id (Content's), the version the editor has open, the language (none: the original).</summary>
    public sealed record CheckRequest(string PostId, int? Version, string? Culture);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder check) =>
        check.MapPost("/", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_CheckPost")
            .WithSummary("Check a post's page against the SEO policy.");

    private static async Task<Results<Ok<CheckResultDto>, ProblemHttpResult>> HandleAsync(CheckRequest request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CheckPostCommand(request.PostId, request.Version, request.Culture), ct)).ToOkResult();
}
