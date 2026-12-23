using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;

/// <summary>
/// Module.Tournament's public list, anonymous, with the request's tenant, through the gateway:
/// <c>GET /api/tournament/public/tournaments?lang=&amp;page=&amp;pageSize=</c> (published tournaments only, newest first).
/// A 404 means the module is not installed for the tenant: none. Anything else that fails throws
/// <see cref="SiteListsUnavailableException"/> (the file answers 503 and Site keeps what it has).
/// </summary>
public sealed class TournamentSiteList(SeoGateway gateway, ILogger<TournamentSiteList> log) : ISiteTournaments
{
    private sealed record ListWire(IReadOnlyList<ItemWire>? Items, int Total);
    private sealed record ItemWire(int Id);
    private sealed record MatchListWire(IReadOnlyList<MatchItemWire>? Items, int Total);
    private sealed record MatchItemWire(int Id, IReadOnlyList<int>? Numbers, IReadOnlyList<int>? Teams);

    public async Task<SiteTournamentPage> PageAsync(int page, int pageSize, CancellationToken ct)
    {
        var path = $"api/tournament/public/tournaments?lang=en&page={page.ToString(CultureInfo.InvariantCulture)}&pageSize={pageSize.ToString(CultureInfo.InvariantCulture)}";
        try
        {
            using var response = await gateway.Client().GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return new(0, []);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Tournament answered {Status} for {Path}", (int)response.StatusCode, path);
                throw new SiteListsUnavailableException($"Tournament's list answered {(int)response.StatusCode}.");
            }
            var list = await response.Content.ReadFromJsonAsync<ListWire>(SeoGateway.Json, ct);
            return list?.Items is null
                ? throw new SiteListsUnavailableException("Tournament's list answered nothing.")
                : new SiteTournamentPage(list.Total, [.. list.Items.Select(i => i.Id).Where(id => id > 0)]);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "Tournament did not answer for {Path}", path);
            throw new SiteListsUnavailableException("Tournament's list could not be read.", e);
        }
    }

    /// <summary><c>GET /api/tournament/public/matches</c>: a Tournament that does not have it (404) has none.</summary>
    public async Task<SiteMatchPage> MatchesPageAsync(int page, int pageSize, CancellationToken ct)
    {
        var path = $"api/tournament/public/matches?page={page.ToString(CultureInfo.InvariantCulture)}&pageSize={pageSize.ToString(CultureInfo.InvariantCulture)}";
        try
        {
            using var response = await gateway.Client().GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return new(0, []);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Tournament answered {Status} for {Path}", (int)response.StatusCode, path);
                throw new SiteListsUnavailableException($"Tournament's match list answered {(int)response.StatusCode}.");
            }
            var list = await response.Content.ReadFromJsonAsync<MatchListWire>(SeoGateway.Json, ct);
            return list?.Items is null
                ? throw new SiteListsUnavailableException("Tournament's match list answered nothing.")
                : new SiteMatchPage(list.Total, [.. list.Items.Where(i => i.Id > 0).Select(i => new SiteTournamentMatches(i.Id, [.. (i.Numbers ?? []).Where(n => n > 0)], [.. (i.Teams ?? []).Where(n => n > 0)]))]);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "Tournament did not answer for {Path}", path);
            throw new SiteListsUnavailableException("Tournament's match list could not be read.", e);
        }
    }
}
