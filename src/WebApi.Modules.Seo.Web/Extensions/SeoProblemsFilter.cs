using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.Seo.Web.Extensions;

/// <summary>
/// The exceptions that still reach the endpoints, as problem details: a broken domain rule (an aggregate throws
/// <see cref="DomainException"/>) and a lost race on a concurrency token are 409. Expected outcomes come back as an
/// Ardalis Result instead (see <see cref="ResultExtensions"/>). Title and detail are in the request's language. On the module's route group, so it is module code and
/// unloads with the module.
/// </summary>
public sealed class SeoProblemsFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try { return await next(context); }
        catch (DbUpdateConcurrencyException) { return Conflict(Texts.T("Someone else changed this first; reload it and try again.")); }
        // The unique version per tenant (and policy per tenant): two saves of the same version, or two first saves.
        catch (DbUpdateException) { return Conflict(Texts.T("Someone else saved the policy first; reload it and make your change again.")); }
        // The aggregates write their messages with Texts, in the request's language.
        catch (DomainException e) { return Conflict(e.Message); }
    }

    private static IResult Conflict(string detail) =>
        Results.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: ResultExtensions.Title(StatusCodes.Status409Conflict));
}
