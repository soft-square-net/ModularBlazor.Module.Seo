using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;

/// <summary>
/// Content's public lists (wave 9a), anonymous, with the request's tenant, through the gateway:
/// <c>GET /api/content/public/lists/{language}?page=&amp;pageSize=</c>, <c>…/terms/{termIdOrSlug}</c> and
/// <c>…/concepts/{conceptIdOrSlug}</c>, and <c>GET /api/content/public/kinds</c>. 404 (no such term or concept) and 400 (a language Content does not take) are
/// "none"; anything else that fails throws <see cref="SiteListsUnavailableException"/> (the file answers 503).
/// </summary>
public sealed class ContentSiteLists(SeoGateway gateway, ILogger<ContentSiteLists> log) : ISiteLists
{
    public async Task<SiteListPage?> PageAsync(SiteListQuery query, CancellationToken ct)
    {
        var path = Path(query);
        try
        {
            using var response = await gateway.Client().GetAsync(path, ct);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Content answered {Status} for {Path}", (int)response.StatusCode, path);
                throw new SiteListsUnavailableException($"Content's lists answered {(int)response.StatusCode}.");
            }
            return await response.Content.ReadFromJsonAsync<SiteListPage>(SeoGateway.Json, ct)
                   ?? throw new SiteListsUnavailableException("Content's lists answered nothing.");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "Content did not answer for {Path}", path);
            throw new SiteListsUnavailableException("Content's lists could not be read.", e);
        }
    }

    public async Task<IReadOnlyList<SiteListKindPage>> KindsAsync(CancellationToken ct)
    {
        const string path = "api/content/public/kinds";
        try
        {
            using var response = await gateway.Client().GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return [];
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Content answered {Status} for {Path}", (int)response.StatusCode, path);
                throw new SiteListsUnavailableException($"Content's post kinds answered {(int)response.StatusCode}.");
            }
            var kinds = await response.Content.ReadFromJsonAsync<List<KindWire>>(SeoGateway.Json, ct)
                        ?? throw new SiteListsUnavailableException("Content's post kinds answered nothing.");
            return [.. kinds.Select(k => (k.Key, Prefix: k.UrlPrefix?.Trim('/')))
                .Where(k => k.Key is { Length: > 0 } && k.Prefix is { Length: > 0 })
                .Select(k => new SiteListKindPage(k.Key!, k.Prefix!))];
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "Content did not answer for {Path}", path);
            throw new SiteListsUnavailableException("Content's post kinds could not be read.", e);
        }
    }

    private sealed record KindWire(string? Key, string? UrlPrefix);

    /// <summary>The list's address under the gateway, relative to its base.</summary>
    public static string Path(SiteListQuery query)
    {
        var path = "api/content/public/lists/" + Uri.EscapeDataString(query.Language);
        path += query.Kind switch
        {
            SiteListKind.Term => "/terms/" + Uri.EscapeDataString(query.Subject ?? ""),
            SiteListKind.Concept => "/concepts/" + Uri.EscapeDataString(query.Subject ?? ""),
            _ => ""
        };
        return path + "?page=" + query.Page.ToString(CultureInfo.InvariantCulture) + "&pageSize=" + query.PageSize.ToString(CultureInfo.InvariantCulture);
    }
}
