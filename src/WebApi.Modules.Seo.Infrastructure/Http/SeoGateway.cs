using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;

/// <summary>
/// Calls other modules for a check through the gateway (<c>Seo:ApiBaseUrl</c>), never in process, <b>as the caller</b>:
/// with their access token and tenant, so a check only ever sees what the caller may see. Scoped: one per request.
/// </summary>
public sealed class SeoGateway(IHttpClientFactory clients, IHttpContextAccessor accessor, ITenantContext tenant, IOptions<SeoOptions> options)
{
    public const string ClientName = "seo-checks";

    /// <summary>The tenant the calls are for: the request's <c>X-Tenant</c>, else the resolved tenant.</summary>
    public string? TenantId =>
        accessor.HttpContext?.Request.Headers[TenancyNames.Header].ToString() is { Length: > 0 } header ? header : tenant.TenantId;

    /// <summary>The address the request came in at (the gateway's public origin), for Storage's relative paths.</summary>
    public string? RequestOrigin =>
        accessor.HttpContext?.Request is { Host.HasValue: true } request ? $"{request.Scheme}://{request.Host.Value}" : null;

    /// <summary>A client for the gateway: its base address (ending in '/'), the caller's token and the tenant.</summary>
    public HttpClient Client()
    {
        var http = clients.CreateClient(ClientName);
        http.BaseAddress = new Uri(options.Value.ApiBaseUrl.TrimEnd('/') + "/");
        if (accessor.HttpContext?.Request.Headers.Authorization.ToString() is { Length: > 0 } authorization)
            http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", authorization);
        if (TenantId is { } tenantId) http.DefaultRequestHeaders.TryAddWithoutValidation(TenancyNames.Header, tenantId);
        return http;
    }

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Content's post as the caller may see it: <c>GET /api/content/posts/{id}</c> (the working copy, its translations and
/// slugs). 404 and 403 are "not found" (Content answers 404 to someone who may not read it); anything else that fails is
/// "unavailable".
/// </summary>
public sealed class ContentPostSource(SeoGateway gateway, ILogger<ContentPostSource> log) : IPostSource
{
    public async Task<(PostReadStatus Status, SourcePost? Post)> GetAsync(string postId, CancellationToken ct)
    {
        try
        {
            using var response = await gateway.Client().GetAsync($"api/content/posts/{Uri.EscapeDataString(postId)}", ct);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest) return (PostReadStatus.NotFound, null);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Content answered {Status} for post {Post}", (int)response.StatusCode, postId);
                return (PostReadStatus.Unavailable, null);
            }
            var post = await response.Content.ReadFromJsonAsync<SourcePost>(SeoGateway.Json, ct);
            return post?.Document is null ? (PostReadStatus.Unavailable, null) : (PostReadStatus.Found, post);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "Content did not answer for post {Post}", postId);
            return (PostReadStatus.Unavailable, null);
        }
    }
}

/// <summary>
/// DynamicFields' head values resolved with the post kind's search and sharing defaults
/// (<c>POST /api/dynamicfields/content/seo-defaults</c>, as the caller). Null when it does not answer with them, including
/// from a DynamicFields without the route.
/// </summary>
public sealed class GatewaySeoDefaultsSource(SeoGateway gateway, ILogger<GatewaySeoDefaultsSource> log) : ISeoDefaultsSource
{
    public async Task<ResolvedSeoCheck?> ResolveAsync(RenderContent post, string culture, string? siteName, CancellationToken ct)
    {
        try
        {
            using var response = await gateway.Client().PostAsJsonAsync("api/dynamicfields/content/seo-defaults",
                new { root = GatewayRichResultSource.Node(post, depth: 1), culture, siteName }, SeoGateway.Json, ct);
            if (!response.IsSuccessStatusCode)
            {
                log.LogDebug("DynamicFields answered {Status} to resolve the search and sharing defaults", (int)response.StatusCode);
                return null;
            }
            var resolved = await response.Content.ReadFromJsonAsync<ResolvedSeoCheck>(SeoGateway.Json, ct);
            return resolved is { Title: not null, Description: not null, ShareTitle: not null, ShareDescription: not null, Image: not null } ? resolved : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "DynamicFields did not resolve the search and sharing defaults");
            return null;
        }
    }
}

/// <summary>
/// DynamicFields' rich-result check (<c>POST /api/dynamicfields/content/rich-result</c>, as the caller). Null when it
/// does not answer with one, including from a DynamicFields without the route.
/// </summary>
public sealed class GatewayRichResultSource(SeoGateway gateway, ILogger<GatewayRichResultSource> log) : IRichResultSource
{
    private sealed record Requirement(string? Feature);
    private sealed record Report(Requirement? Requirement, IReadOnlyList<RichResultGap>? Missing);

    public async Task<RichResultCheck?> CheckAsync(RenderContent post, CancellationToken ct)
    {
        try
        {
            using var response = await gateway.Client().PostAsJsonAsync("api/dynamicfields/content/rich-result",
                new { root = Node(post, depth: 1) }, SeoGateway.Json, ct);
            if (!response.IsSuccessStatusCode)
            {
                log.LogDebug("DynamicFields answered {Status} to the rich-result check", (int)response.StatusCode);
                return null;
            }
            var report = await response.Content.ReadFromJsonAsync<Report>(SeoGateway.Json, ct);
            return report is { Requirement: { } requirement, Missing: { } missing } ? new RichResultCheck(requirement.Feature, missing) : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "DynamicFields did not answer the rich-result check");
            return null;
        }
    }

    /// <summary>The tree as DynamicFields takes it: content and style are objects, also when the post has none.</summary>
    internal static object Node(RenderContent c, int depth) => new
    {
        field = c.Field,
        fieldVersion = c.FieldVersion,
        content = Object(c.Content),
        style = Object(c.Style),
        nodeId = c.NodeId,
        children = depth >= 12 ? [] : (c.Children ?? []).Select(child => Node(child, depth + 1)).ToArray()
    };

    private static JsonElement Object(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object ? value : JsonSerializer.SerializeToElement(new Dictionary<string, string>());
}

/// <summary>
/// DynamicFields' fields and displays for the renderer: the library's <see cref="HttpRenderCatalogSource"/>
/// (<c>GET /api/dynamicfields/fields/{key}/versions/{n}</c>, <c>POST /api/dynamicfields/displays/resolve</c>) through the
/// gateway. Published field versions are cached for good, displays for five minutes, per tenant (the library's caches).
/// </summary>
public sealed class GatewayRenderCatalogSource(SeoGateway gateway) : IRenderCatalogSource
{
    public Task<RenderField?> FieldAsync(string key, int version, CancellationToken ct = default) => Source().FieldAsync(key, version, ct);

    public Task<IReadOnlyList<DisplayResolution>> ResolveAsync(IReadOnlyList<DisplayRequest> requests, CancellationToken ct = default) =>
        Source().ResolveAsync(requests, ct);

    private HttpRenderCatalogSource Source()
    {
        var tenant = gateway.TenantId;
        return new HttpRenderCatalogSource(gateway.Client(), () => tenant);
    }
}

/// <summary>
/// Storage's image information (<c>GET /api/storage/items/{id}/image</c>, as the caller): widths and heights for the
/// lead image and social card rules, renditions for the page, the alternative text Storage keeps. A file that is not an
/// image, or that Storage does not answer for, is left out.
/// </summary>
public sealed class StorageImageSource(SeoGateway gateway, ILogger<StorageImageSource> log) : IImageSource
{
    /// <summary>The most files looked up for one check.</summary>
    public const int MaxFiles = 60;

    public string? AssetOrigin => gateway.RequestOrigin;

    public async Task<IReadOnlyDictionary<string, RenderImage>> ImagesAsync(IReadOnlyCollection<string> fileIds, CancellationToken ct)
    {
        var found = new Dictionary<string, RenderImage>(StringComparer.Ordinal);
        if (fileIds.Count == 0) return found;
        var http = gateway.Client();
        foreach (var id in fileIds.Take(MaxFiles))
        {
            try
            {
                using var response = await http.GetAsync($"api/storage/items/{Uri.EscapeDataString(id)}/image", ct);
                if (!response.IsSuccessStatusCode) continue; // not an image, gone, not the caller's to see
                var info = await response.Content.ReadFromJsonAsync<JsonElement>(SeoGateway.Json, ct);
                if (info.ValueKind == JsonValueKind.Object) found[id] = RenderImage.FromStorage(info) with { FileId = id };
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                          || (e is TaskCanceledException && !ct.IsCancellationRequested))
            {
                log.LogDebug(e, "Storage did not answer for file {File}; it is left out of the check", id);
                break;
            }
        }
        return found;
    }
}
