using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;

/// <summary>
/// Keywords' concepts for the check's keyword links: <c>GET /api/keywords/concepts/{id}</c> as the caller (the only route
/// with every label and the <c>sameAs</c> links), read the way Content reads them for its public post: retired concepts
/// and hidden labels (misspellings) left out, the shown label first and the alternatives after it. Each answer is kept
/// five minutes per tenant.
/// </summary>
public sealed class KeywordsConceptSource(SeoGateway gateway, IMemoryCache cache, ILoggerFactory loggers) : IConceptSource
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Seo.Keywords");

    public async Task<IReadOnlyList<PostConcept>?> ConceptsAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        var tenant = gateway.TenantId ?? "";
        var found = new Dictionary<string, PostConcept?>(StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out _)) continue; // Keywords numbers its concepts
            if (cache.TryGetValue(Key(tenant, id), out PostConcept? hit)) found[id] = hit;
            else missing.Add(id);
        }
        var failed = false;
        if (missing.Count > 0)
        {
            var http = gateway.Client();
            foreach (var id in missing)
            {
                var (ok, concept) = await FetchAsync(http, id, ct);
                if (!ok) { failed = true; continue; }
                found[id] = concept;
                cache.Set(Key(tenant, id), concept, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Lifetime, Size = 1 });
            }
        }
        var concepts = found.Values.OfType<PostConcept>().ToList();
        return failed && found.Count == 0 ? null : concepts;
    }

    private async Task<(bool Ok, PostConcept? Concept)> FetchAsync(HttpClient http, string id, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync($"api/keywords/concepts/{id}", ct);
            if (response.StatusCode == HttpStatusCode.NotFound
                && response.Content.Headers.ContentType?.MediaType is "application/problem+json") return (true, null); // no such concept
            if (!response.IsSuccessStatusCode)
            {
                _log.LogDebug("Keywords answered {Status} for concept {Concept}", (int)response.StatusCode, id);
                return (false, null);
            }
            var wire = await response.Content.ReadFromJsonAsync<ConceptWire>(SeoGateway.Json, ct);
            return (true, wire is null ? null : Of(id, wire));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _log.LogDebug(e, "Keywords did not answer for concept {Concept}", id);
            return (false, null);
        }
    }

    /// <summary>The concept as a renderer links it; null for a retired one.</summary>
    public static PostConcept? Of(string id, ConceptWire wire)
    {
        if (string.Equals(wire.Status, "Retired", StringComparison.OrdinalIgnoreCase)) return null;
        var labels = (wire.Labels ?? []).Where(l => !string.IsNullOrWhiteSpace(l.Language) && !string.IsNullOrWhiteSpace(l.Text)
                                                    && !string.Equals(l.Kind, "Hidden", StringComparison.OrdinalIgnoreCase))
            .GroupBy(l => l.Language!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var texts = g.OrderBy(l => string.Equals(l.Kind, "Alternate", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .Select(l => l.Text!.Trim()).Distinct(StringComparer.Ordinal).ToList();
                return new PostConceptNames(g.Key, texts[0], [.. texts.Skip(1)]);
            }).ToList();
        return new PostConcept(id, wire.Slug ?? id, labels, [.. (wire.SameAs ?? []).Where(u => !string.IsNullOrWhiteSpace(u))]);
    }

    private static string Key(string tenant, string id) => $"seo:concept:{tenant}:{id}";

    /// <summary>What is read of Keywords' <c>ConceptDto</c>.</summary>
    public sealed record ConceptWire(int Id, string? Slug, string? Status, IReadOnlyList<LabelWire>? Labels, IReadOnlyList<string>? SameAs);

    public sealed record LabelWire(string? Language, string? Text, string? Kind);
}

/// <summary>
/// Content's published posts as readers get them, for the link graph: <c>GET /api/content/public/{publicId}</c> and
/// <c>/render?culture=</c>, anonymous, with the tenant of the event being handled (<see cref="SeoGateway.TenantId"/>).
/// 404 and 410: not found (taken down since). Anything else that fails throws, so the inbox handles the event again later.
/// </summary>
public sealed class ContentPublishedPostSource(SeoGateway gateway) : IPublishedPostSource
{
    public async Task<JsonElement?> PostAsync(string publicId, CancellationToken ct)
    {
        using var response = await SendAsync($"api/content/public/{Uri.EscapeDataString(publicId)}", ct);
        if (response is null) return null;
        return await response.Content.ReadFromJsonAsync<JsonElement>(SeoGateway.Json, ct);
    }

    public async Task<PublishedPage?> PageAsync(string publicId, string? culture, CancellationToken ct)
    {
        var path = $"api/content/public/{Uri.EscapeDataString(publicId)}/render";
        if (!string.IsNullOrWhiteSpace(culture)) path += "?culture=" + Uri.EscapeDataString(culture);
        using var response = await SendAsync(path, ct);
        if (response is null) return null;
        var html = await response.Content.ReadAsStringAsync(ct);
        var language = response.Content.Headers.ContentLanguage.FirstOrDefault();
        return new PublishedPage(html, language ?? culture);
    }

    private async Task<HttpResponseMessage?> SendAsync(string path, CancellationToken ct)
    {
        var response = await gateway.Client().GetAsync(path, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            response.Dispose();
            return null;
        }
        if (!response.IsSuccessStatusCode)
        {
            var status = (int)response.StatusCode;
            response.Dispose();
            throw new HttpRequestException($"Content answered {status} for {path}; the link graph will read it again.");
        }
        return response;
    }
}
