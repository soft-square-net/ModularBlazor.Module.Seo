using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Web.Suggestions;

/// <summary>
/// GET /suggestions/{postId}?culture=: the keyword suggestions of one language of a post (none: its original language),
/// merged and ranked, with their reasons in the caller's language. The cheap sources (text match, used together,
/// section) are asked once per post version; the answers are kept. The caller must be able to read the post (404
/// otherwise); 503 when Content or DynamicFields does not answer.
/// </summary>
public sealed class Get : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder suggestions) =>
        suggestions.MapGet("/{postId}", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_GetSuggestions")
            .WithSummary("The keyword suggestions of a post: concepts it should carry, with reasons.");

    private static async Task<Results<Ok<PostSuggestionsDto>, ProblemHttpResult>> HandleAsync(string postId, string? culture, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetSuggestionsQuery(postId, culture), ct)).ToOkResult();
}

/// <summary>
/// POST /suggestions/{postId}/ai?culture=: asks every source, those that run only on request too (Module.Ai's
/// "Suggest with AI", which checks <c>ai.use</c> itself). Needs the right to edit the post. Their answers are kept for
/// this version.
/// </summary>
public sealed class Ask : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder suggestions) =>
        suggestions.MapPost("/{postId}/ai", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_AskSuggestions")
            .WithSummary("Ask every keyword source, the on-request ones (AI) too.");

    private static async Task<Results<Ok<PostSuggestionsDto>, ProblemHttpResult>> HandleAsync(string postId, string? culture, ISender sender, CancellationToken ct) =>
        (await sender.Send(new AskSuggestionsCommand(postId, culture), ct)).ToOkResult();
}

/// <summary>POST /suggestions/{postId}/dismiss: dismisses a concept (<c>conceptId</c>) or a new name (<c>name</c>) on the post. Needs the right to edit it.</summary>
public sealed class Dismiss : IEndpoint
{
    /// <summary>The request body: the concept's id, or the new name.</summary>
    public sealed record SuggestionDismissal(string? ConceptId, string? Name);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder suggestions) =>
        suggestions.MapPost("/{postId}/dismiss", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_DismissSuggestion")
            .WithSummary("Dismiss a keyword suggestion on a post.");

    private static async Task<Results<Ok<DismissedDto>, ProblemHttpResult>> HandleAsync(string postId, SuggestionDismissal dismissal, ISender sender,
        CancellationToken ct) =>
        (await sender.Send(new DismissSuggestionCommand(postId, dismissal.ConceptId, dismissal.Name), ct)).ToOkResult();
}

/// <summary>DELETE /suggestions/{postId}/dismiss?conceptId=&amp;name=: undoes a dismissal. Needs the right to edit the post.</summary>
public sealed class Restore : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder suggestions) =>
        suggestions.MapDelete("/{postId}/dismiss", HandleAsync)
            .RequireAuthorization()
            .WithName("Seo_RestoreSuggestion")
            .WithSummary("Undo a dismissal: the suggestion may come back.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(string postId, string? conceptId, string? name, ISender sender,
        CancellationToken ct) =>
        (await sender.Send(new RestoreSuggestionCommand(postId, conceptId, name), ct)).ToNoContentResult();
}
