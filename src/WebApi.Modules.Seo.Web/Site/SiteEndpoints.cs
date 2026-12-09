using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.Web.Site;

/// <summary>
/// The public answers Site reads and forwards (phase 3; docs/site.md). Anonymous, like the site's pages; the tenant comes
/// from the host name or <c>X-Tenant</c>. Every answer follows the environment's indexable flag.
/// </summary>
internal static class SiteCache
{
    /// <summary>How long Site and caches keep the JSON answers: a minute (the policy rarely changes; Site checks the version).</summary>
    public const int JsonSeconds = 60;

    public static void Keep(HttpContext http, int seconds) =>
        http.Response.Headers.CacheControl = $"public, max-age={seconds}";
}

/// <summary>GET /site/settings.json: indexable, AMP, the hosts, the languages, the tag pages' path, thin tags, llms.txt.</summary>
public sealed class GetSiteSettings : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder site) =>
        site.MapGet("/settings.json", HandleAsync)
            .AllowAnonymous()
            .WithName("Seo_GetSiteSettings")
            .WithSummary("What Site needs of the SEO policy: indexable, AMP, hosts, languages, tag pages, thin tags.");

    private static async Task<Results<Ok<SiteSettingsDto>, ProblemHttpResult>> HandleAsync(HttpContext http, ISender sender, CancellationToken ct)
    {
        SiteCache.Keep(http, SiteCache.JsonSeconds);
        return (await sender.Send(new GetSiteSettingsQuery(), ct)).ToOkResult();
    }
}

/// <summary>GET /site/redirects.json: every manual redirect, by old address.</summary>
public sealed class GetSiteRedirects : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder site) =>
        site.MapGet("/redirects.json", HandleAsync)
            .AllowAnonymous()
            .WithName("Seo_GetSiteRedirects")
            .WithSummary("The site's manual redirects (301, 302, 410), for Site to apply.");

    private static async Task<Results<Ok<SiteRedirectsDto>, ProblemHttpResult>> HandleAsync(HttpContext http, ISender sender, CancellationToken ct)
    {
        SiteCache.Keep(http, SiteCache.JsonSeconds);
        return (await sender.Send(new GetSiteRedirectsQuery(), ct)).ToOkResult();
    }
}

/// <summary>
/// GET /site/head.json?page=home|section|tag&amp;language=&amp;name=&amp;description=&amp;concept=&amp;pageNumber=: a
/// site page's title, description and noindex.
/// </summary>
public sealed class GetSiteHead : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder site) =>
        site.MapGet("/head.json", HandleAsync)
            .AllowAnonymous()
            .WithName("Seo_GetSiteHead")
            .WithSummary("The title, description and noindex of a home, section or tag page.");

    private static async Task<Results<Ok<SiteHeadDto>, ProblemHttpResult>> HandleAsync(HttpContext http, ISender sender, CancellationToken ct,
        string? page = null, string? language = null, string? name = null, string? description = null, string? concept = null, int? pageNumber = null)
    {
        SiteCache.Keep(http, SiteCache.JsonSeconds);
        return (await sender.Send(new GetSiteHeadQuery(page, language, name, description, concept, pageNumber ?? 1), ct)).ToOkResult();
    }
}

/// <summary>
/// GET /site/profile.json?language=: the publication's name, other name, logo and <c>sameAs</c> in a language, for the
/// <c>publisher</c> of the site's JSON-LD.
/// </summary>
public sealed class GetSiteProfile : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder site) =>
        site.MapGet("/profile.json", HandleAsync)
            .AllowAnonymous()
            .WithName("Seo_GetSiteProfile")
            .WithSummary("The publication's name, logo and profiles in a language, for the publisher of the JSON-LD.");

    private static async Task<Results<Ok<SiteProfileDto>, ProblemHttpResult>> HandleAsync(HttpContext http, ISender sender, CancellationToken ct,
        string? language = null)
    {
        SiteCache.Keep(http, SiteCache.JsonSeconds);
        return (await sender.Send(new GetSiteProfileQuery(language), ct)).ToOkResult();
    }
}

/// <summary>
/// GET /site/{**path}: a file of the site Module.Seo builds, as Site forwards it: <c>robots.txt</c>,
/// <c>.well-known/tdmrep.json</c>, the sitemaps (<c>sitemap.xml</c>, its parts, <c>sitemap-news.xml</c>), the feeds
/// (<c>{language}/…/feed.xml</c>, <c>atom.xml</c>) and <c>llms.txt</c>; 404 for any other path, 503 when Content's lists
/// cannot be read.
/// Mapped after the JSON answers, which win over it.
/// </summary>
public sealed class GetSiteFile : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder site) =>
        site.MapGet("/{**path}", HandleAsync)
            .AllowAnonymous()
            .WithName("Seo_GetSiteFile")
            .WithSummary("A crawl file of the site: robots.txt, .well-known/tdmrep.json, the sitemaps, the feeds and llms.txt.")
            .Produces<string>(StatusCodes.Status200OK, "text/plain", "application/json", "application/xml", "application/rss+xml", "application/atom+xml");

    private static async Task<IResult> HandleAsync(string? path, HttpContext http, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetSiteFileQuery(path), ct);
        if (!result.IsSuccess) return result.ToProblem();
        SiteCache.Keep(http, result.Value.MaxAgeSeconds);
        return Results.Text(result.Value.Body, result.Value.ContentType);
    }
}
