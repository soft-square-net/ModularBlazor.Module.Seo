using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;

/// <summary>
/// The tenant's active concepts for the text match: Keywords' <c>GET /api/keywords/concepts?page=&amp;pageSize=100</c>
/// (retired ones left out), page by page as the caller, up to <see cref="SeoOptions.MaxSuggestionConcepts"/>. Each
/// concept brings its name and its other visible labels (Keywords' <c>alternateNames</c>, every language, at most eight).
/// The list is kept <see cref="SeoOptions.ConceptDirectoryMinutes"/> per tenant. Null when the first page does not come
/// (Keywords not installed, refused, down); a later page that fails keeps what came.
/// </summary>
public sealed class KeywordsConceptDirectory(SeoGateway gateway, IMemoryCache cache, IOptions<SeoOptions> options, ILoggerFactory loggers)
    : IConceptDirectory
{
    public const int PageSize = 100;

    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Seo.Keywords");

    public async Task<IReadOnlyList<DirectoryConcept>?> ConceptsAsync(CancellationToken ct)
    {
        var key = $"seo:concept-directory:{gateway.TenantId}";
        if (cache.TryGetValue(key, out IReadOnlyList<DirectoryConcept>? kept) && kept is not null) return kept;

        var max = Math.Max(PageSize, options.Value.MaxSuggestionConcepts);
        var concepts = new List<DirectoryConcept>();
        var http = gateway.Client();
        for (var page = 1; concepts.Count < max; page++)
        {
            ConceptPageWire? wire;
            try
            {
                using var response = await http.GetAsync($"api/keywords/concepts?page={page.ToString(CultureInfo.InvariantCulture)}&pageSize={PageSize}", ct);
                if (!response.IsSuccessStatusCode)
                {
                    _log.LogDebug("Keywords answered {Status} for page {Page} of the concepts", (int)response.StatusCode, page);
                    if (page == 1) return null;
                    break;
                }
                wire = await response.Content.ReadFromJsonAsync<ConceptPageWire>(SeoGateway.Json, ct);
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                          || (e is TaskCanceledException && !ct.IsCancellationRequested))
            {
                _log.LogDebug(e, "Keywords did not answer for page {Page} of the concepts", page);
                if (page == 1) return null;
                break;
            }
            var items = wire?.Items ?? [];
            concepts.AddRange(items.Select(Of).OfType<DirectoryConcept>());
            if (items.Count < PageSize || (wire?.Total ?? 0) <= page * PageSize) break;
        }
        IReadOnlyList<DirectoryConcept> result = concepts.Count > max ? concepts[..max] : concepts;
        cache.Set(key, result, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(Math.Max(1, options.Value.ConceptDirectoryMinutes)),
            Size = 1
        });
        return result;
    }

    /// <summary>A concept of Keywords' list (which leaves retired ones out); null for one without a name.</summary>
    public static DirectoryConcept? Of(ConceptWire wire)
    {
        if (string.IsNullOrWhiteSpace(wire.Name)) return null;
        var labels = new[] { wire.Name }.Concat(wire.AlternateNames ?? []).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Trim())
            .Distinct(StringComparer.Ordinal).ToList();
        return new DirectoryConcept(wire.Id.ToString(CultureInfo.InvariantCulture), wire.Name.Trim(), wire.Type, labels);
    }

    /// <summary>What is read of Keywords' <c>ConceptPage</c>.</summary>
    public sealed record ConceptPageWire(IReadOnlyList<ConceptWire>? Items, int Page, int PageSize, int Total);

    /// <summary>What is read of Keywords' <c>ConceptSummaryDto</c>.</summary>
    public sealed record ConceptWire(int Id, string? Slug, string? Type, string? Name, IReadOnlyList<string>? AlternateNames);
}
