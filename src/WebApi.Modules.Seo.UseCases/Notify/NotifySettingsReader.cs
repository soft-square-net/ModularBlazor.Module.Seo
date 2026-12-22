using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

/// <summary>Reads the tenant's notification settings, and what follows from them: the site's address, its sitemaps, the IndexNow key.</summary>
public sealed class NotifySettingsReader(IRepository<NotifySettings> settings, INotifySecrets secrets, PolicyReader policies,
    ITenantContext tenant, IEnumerable<ISiteFile> files)
{
    public const string IndexNowSubject = IndexNowEngine.SecretSubject;

    public Task<NotifySettings?> CurrentAsync(CancellationToken ct) => settings.FirstOrDefaultAsync(new NotifySettingsSpec(), ct);

    /// <summary>The IndexNow key when IndexNow is on and the key can be read; null otherwise.</summary>
    public async Task<string?> IndexNowKeyAsync(CancellationToken ct)
    {
        if (await CurrentAsync(ct) is not { Enabled: true, IndexNow: true, IndexNowKeyRef: { } reference }) return null;
        return await secrets.RevealAsync(tenant.TenantId ?? "", IndexNowSubject, reference, ct);
    }

    /// <summary>The site's public address: the setting, else https:// and the publication profile's primary host; null when neither is known.</summary>
    public async Task<string?> SiteBaseAsync(NotifySettings? current, CancellationToken ct)
    {
        if (current?.SiteUrl is { Length: > 0 } url) return url;
        var host = ResolvePolicyHandler.SiteHost((await policies.CurrentAsync(ct)).Policy, null, tenant.Tenant);
        return string.IsNullOrWhiteSpace(host) ? null : "https://" + host.Trim().TrimEnd('/');
    }

    /// <summary>
    /// A path in a language as the address to tell the engines: when the language is served on a host of its own (the
    /// publication profile's host for it), the whole address on that host; otherwise the path alone (it joins the site's
    /// address when it is sent). A site address set on the Search engines page wins: every path stays a path.
    /// </summary>
    public static string Qualify(NotifySettings? current, PolicyDocument policy, TenantInfo? tenant, string? culture, string path)
    {
        // A rooted path ("/ar/a") parses as an absolute file address on Linux: only http and https addresses are already whole.
        if (current?.SiteUrl is { Length: > 0 } || (Uri.TryCreate(path, UriKind.Absolute, out var whole) && whole.Scheme is "http" or "https")) return path;
        var host = ResolvePolicyHandler.SiteHost(policy, culture, tenant);
        return host is null || host == ResolvePolicyHandler.SiteHost(policy, null, tenant) ? path : "https://" + host + "/" + path.TrimStart('/');
    }

    /// <summary>The site's sitemap and news sitemap addresses, from the files that serve them.</summary>
    public IReadOnlyList<string> Sitemaps(string siteBase) =>
        [.. files.Select(f => f.SitemapPath).OfType<string>().Distinct(StringComparer.Ordinal).Select(p => $"{siteBase}/{p.TrimStart('/')}")];

    /// <summary>A path of the site as an absolute address (an address that is absolute stays).</summary>
    public static string Absolute(string siteBase, string pathOrUrl) =>
        Uri.TryCreate(pathOrUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? pathOrUrl : siteBase + "/" + pathOrUrl.TrimStart('/');
}
