using soft.square.net.WebApi.Modules.Seo.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Indexing;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.Site;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Site;

/// <summary>
/// A file of the site that Module.Seo builds and Site forwards (<c>GET /api/seo/site/{**path}</c>): <c>robots.txt</c> and
/// <c>/.well-known/tdmrep.json</c> (wave 9c); the sitemaps, the feeds and <c>llms.txt</c> (wave 10b, <c>SitemapFiles.cs</c>
/// and <c>FeedFiles.cs</c>), each one more <see cref="ISiteFile"/> registered in the module's services. A path no file
/// serves is 404; a file that cannot read Content's lists (<see cref="SiteListsUnavailableException"/>) is 503.
/// </summary>
public interface ISiteFile
{
    /// <summary>Whether this file answers <paramref name="path"/> (no leading <c>/</c>: <c>robots.txt</c>, <c>ar/feed.xml</c>).</summary>
    bool Serves(string path);

    /// <summary>
    /// The path of the sitemap (or sitemap index) this file is, which <c>robots.txt</c> lists as <c>Sitemap:</c> on the
    /// primary host; null for any other file.
    /// </summary>
    string? SitemapPath => null;

    /// <summary>The file, or null when there is none for this request (404): <c>llms.txt</c> while it is off.</summary>
    Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct);
}

/// <summary>A file's answer: its media type, its text, and how long Site and caches may keep it.</summary>
public sealed record SiteFile(string ContentType, string Body, int MaxAgeSeconds);

/// <summary>What a site file is built from: the path asked for, the policy, whether the environment may be indexed, and the tenant.</summary>
/// <param name="Path">The path, without a leading <c>/</c>.</param>
/// <param name="Policy">The tenant's current policy.</param>
/// <param name="Indexable">Whether this environment may be indexed (<see cref="IEnvironmentIndexing"/>).</param>
/// <param name="Tenant">The tenant (from the host name or <c>X-Tenant</c>).</param>
public sealed record SiteRequest(string Path, PolicySnapshot Policy, bool Indexable, TenantInfo? Tenant)
{
    /// <summary>The site's primary host: the publication's, else another language's, else the tenant's first host name.</summary>
    public string? PrimaryHost => ResolvePolicyHandler.SiteHost(Policy.Policy, null, Tenant);

    /// <summary>The site's public address, which gives its host's scheme and port (<see cref="SeoOptions.PublicBaseUrl"/>); null for https on its standard port.</summary>
    public string? PublicBaseUrl { get; init; }
}

/// <summary>
/// Whether this environment may be indexed: the host's <see cref="IEnvironmentIndexing"/>. A host without it (an older
/// platform) is treated as not indexed, so a staging site never invites crawlers by mistake.
/// </summary>
public sealed class SiteIndexing(IServiceProvider services)
{
    public bool Indexable => services.GetService<IEnvironmentIndexing>()?.Indexable ?? false;
}

/// <summary>
/// <c>robots.txt</c> by crawler group (<see cref="RobotsTxt"/>), with a <c>Sitemap:</c> line on the primary host for every
/// registered sitemap file. Kept an hour (site-and-crawl.md, "Caching and CDN").
/// </summary>
public sealed class RobotsFile(IServiceProvider services) : ISiteFile
{
    public const string Path = "robots.txt";
    public const int MaxAgeSeconds = 3600;

    public bool Serves(string path) => path == Path;

    public Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct)
    {
        var host = request.PrimaryHost;
        // Resolved here, not injected: the sitemap files are ISiteFiles too.
        var sitemaps = host is null
            ? []
            : services.GetServices<ISiteFile>().Select(f => f.SitemapPath).OfType<string>()
                .Select(p => SiteUrls.Absolute(host, "/" + p.TrimStart('/'), request.PublicBaseUrl)).ToList();
        var body = RobotsTxt.Build(request.Policy.Policy.EffectiveSite, request.Indexable, sitemaps);
        return Task.FromResult<SiteFile?>(new SiteFile("text/plain; charset=utf-8", body, MaxAgeSeconds));
    }
}

/// <summary><c>/.well-known/tdmrep.json</c>, following the AI training choice (<see cref="TdmRep"/>). Kept an hour.</summary>
public sealed class TdmRepFile : ISiteFile
{
    public const string Path = ".well-known/tdmrep.json";

    public bool Serves(string path) => path == Path;

    public Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct) =>
        Task.FromResult<SiteFile?>(new SiteFile("application/json", TdmRep.Build(request.Policy.Policy.EffectiveSite, request.Indexable),
            RobotsFile.MaxAgeSeconds));
}

/// <summary><c>GET /site/{**path}</c>: the site file at that path, or 404.</summary>
public sealed record GetSiteFileQuery(string? Path) : IQuery<Result<SiteFile>>;

public sealed class GetSiteFileHandler(IEnumerable<ISiteFile> files, PolicyReader reader, SiteIndexing indexing, ITenantContext tenant,
    IOptions<SeoOptions> options)
    : IQueryHandler<GetSiteFileQuery, Result<SiteFile>>
{
    /// <summary>The 503's detail when Content's lists did not answer (in the caller's language).</summary>
    public const string SiteListsDown = "Content's lists could not be read; try again later.";

    public async ValueTask<Result<SiteFile>> Handle(GetSiteFileQuery query, CancellationToken ct)
    {
        var path = (query.Path ?? "").Trim().TrimStart('/');
        var file = files.FirstOrDefault(f => f.Serves(path));
        if (file is null) return Result<SiteFile>.NotFound(Texts.T("Module.Seo serves no '/{0}'.", path));
        SiteFile? answer;
        try
        {
            answer = await file.ServeAsync(new SiteRequest(path, await reader.CurrentAsync(ct), indexing.Indexable, tenant.Tenant)
            {
                PublicBaseUrl = options.Value.PublicBaseUrl.Trim().Replace("{tenant}", Uri.EscapeDataString(tenant.TenantId ?? ""), StringComparison.Ordinal)
            }, ct);
        }
        catch (SiteListsUnavailableException)
        {
            // Why (Content's status, or the exception) is in Content's client log; the caller reads the general reason.
            return Result<SiteFile>.Unavailable(Texts.T(SiteListsDown));
        }
        return answer is null ? Result<SiteFile>.NotFound(Texts.T("There is no '/{0}' on this site.", path)) : answer;
    }
}
