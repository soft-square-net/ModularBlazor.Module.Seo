using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;

/// <summary>
/// Module.RealEstate's public feed, anonymous, with the request's tenant, through the gateway:
/// <c>GET /api/realestate/public/listings?page=&amp;pageSize=</c> (listings on the market only, oldest first, with when each changed).
/// A 404 means the module is not installed for the tenant: none. Anything else that fails throws
/// <see cref="SiteListsUnavailableException"/> (the file answers 503 and Site keeps what it has).
/// </summary>
public sealed class RealEstateSiteList(SeoGateway gateway, ILogger<RealEstateSiteList> log) : ISiteListings
{
    private sealed record ListWire(IReadOnlyList<ItemWire>? Items, int Total);
    private sealed record ItemWire(int Id, DateTimeOffset? ModifiedAt);

    public async Task<SiteListingPage> PageAsync(int page, int pageSize, CancellationToken ct)
    {
        var path = $"api/realestate/public/listings?lang=en&page={page.ToString(CultureInfo.InvariantCulture)}&pageSize={pageSize.ToString(CultureInfo.InvariantCulture)}";
        try
        {
            using var response = await gateway.Client().GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return new(0, []);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("RealEstate answered {Status} for {Path}", (int)response.StatusCode, path);
                throw new SiteListsUnavailableException($"RealEstate's feed answered {(int)response.StatusCode}.");
            }
            var list = await response.Content.ReadFromJsonAsync<ListWire>(SeoGateway.Json, ct);
            return list?.Items is null
                ? throw new SiteListsUnavailableException("RealEstate's feed answered nothing.")
                : new SiteListingPage(list.Total, [.. list.Items.Where(i => i.Id > 0).Select(i => new SiteListingEntry(i.Id, i.ModifiedAt))]);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "RealEstate did not answer for {Path}", path);
            throw new SiteListsUnavailableException("RealEstate's feed could not be read.", e);
        }
    }
}
