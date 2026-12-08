using Ardalis.Result;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.Web.Extensions;

/// <summary>
/// Turns a use case's Ardalis <see cref="Result{T}"/> into the HTTP response: the value on success, otherwise a
/// problem-details response with the result's messages as <c>detail</c>, its title and detail in the request's language
/// (<see cref="Texts"/>: the platform sets the UI culture from Accept-Language). The status code stays the machine-readable part. The typed results keep the response type in
/// the OpenAPI document (Ok&lt;T&gt; is 200 with T, Created&lt;T&gt; is 201 with T).
/// </summary>
public static class ResultExtensions
{
    public static Results<Ok<T>, ProblemHttpResult> ToOkResult<T>(this Result<T> result) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblem();

    public static Results<Created<T>, ProblemHttpResult> ToCreatedResult<T>(this Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? TypedResults.Created(location(result.Value), result.Value) : result.ToProblem();

    public static Results<NoContent, ProblemHttpResult> ToNoContentResult(this Result result) =>
        result.IsSuccess ? TypedResults.NoContent() : result.ToProblem();

    public static ProblemHttpResult ToProblem(this Ardalis.Result.IResult result)
    {
        var status = result.Status switch
        {
            ResultStatus.NotFound => StatusCodes.Status404NotFound,
            ResultStatus.Forbidden => StatusCodes.Status403Forbidden,
            ResultStatus.Unauthorized => StatusCodes.Status401Unauthorized,
            ResultStatus.Conflict => StatusCodes.Status409Conflict,
            ResultStatus.Invalid => StatusCodes.Status400BadRequest,
            ResultStatus.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };
        return TypedResults.Problem(detail: Detail(result), statusCode: status, title: Title(status));
    }

    /// <summary>
    /// The problem's title in the request's language: ASP.NET's default ("Service Unavailable", …) is always English.
    /// </summary>
    public static string Title(int status) => status switch
    {
        StatusCodes.Status400BadRequest => Texts.T("The request is not valid."),
        StatusCodes.Status401Unauthorized => Texts.T("Sign in first."),
        StatusCodes.Status403Forbidden => Texts.T("You may not do this."),
        StatusCodes.Status404NotFound => Texts.T("It was not found."),
        StatusCodes.Status409Conflict => Texts.T("It changed meanwhile."),
        StatusCodes.Status503ServiceUnavailable => Texts.T("A service it needs is not available."),
        _ => Texts.T("Something went wrong on the server.")
    };

    /// <summary>
    /// The messages, joined. Most are already in the request's language (the use cases write them with <see cref="Texts"/>);
    /// the check's "could not reach" errors stay English in the result and are put in the caller's language here.
    /// </summary>
    private static string? Detail(Ardalis.Result.IResult result)
    {
        var messages = result.Errors.Select(SeoCheckProblems.Localize).Concat(result.ValidationErrors.Select(e => e.ErrorMessage)).ToArray();
        return messages.Length == 0 ? null : string.Join("; ", messages);
    }
}
