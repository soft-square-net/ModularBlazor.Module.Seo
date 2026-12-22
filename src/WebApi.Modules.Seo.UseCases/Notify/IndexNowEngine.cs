using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

/// <summary>
/// IndexNow (indexnow.org): one POST with the changed and the removed addresses of a host and the site's key; the engine
/// that takes it shares it with the others (Bing, Yandex, Naver, Seznam, Yep). The key is also served by the site as
/// <c>/{key}.txt</c> (<see cref="IndexNowKeyFile"/>), which is how the engines check the request comes from the site's owner.
/// </summary>
public sealed class IndexNowEngine(IHttpClientFactory http, INotifySecrets secrets) : INotifyEngine
{
    public const string SecretSubject = "indexnow";
    public const string ClientName = "seo-notify";

    /// <summary>The most addresses in one request (the protocol's limit).</summary>
    public const int MaxUrls = 10_000;

    public string Name => NotifyEngines.IndexNow;

    public async Task<NotifyOutcome> SendAsync(NotifyRequest request, CancellationToken ct)
    {
        var s = request.Settings;
        if (s.IndexNowKeyRef is null || await secrets.RevealAsync(request.TenantId, SecretSubject, s.IndexNowKeyRef, ct) is not { Length: > 0 } key)
            return NotifyOutcome.Refused(null, "There is no IndexNow key; save the settings with IndexNow on to make one.");
        var endpoint = s.IndexNowEndpoint ?? NotifySettings.DefaultIndexNowEndpoint;
        var urls = request.Updated.Concat(request.Deleted).Distinct(StringComparer.Ordinal).Take(MaxUrls).ToList();
        if (urls.Count == 0) return NotifyOutcome.Refused(null, "There was no address to send.");

        var client = http.CreateClient(ClientName);
        var answers = new List<string>();
        NotifyOutcome? worst = null;
        var status = 200;
        // The protocol takes the addresses of one host per request.
        foreach (var group in urls.GroupBy(u => new Uri(u).Host, StringComparer.OrdinalIgnoreCase))
        {
            // A language served on a host of its own keeps its key file on that host.
            var home = Uri.TryCreate(request.SiteBase, UriKind.Absolute, out var site) && string.Equals(site.Host, group.Key, StringComparison.OrdinalIgnoreCase)
                ? request.SiteBase : new Uri(group.First()).GetLeftPart(UriPartial.Authority);
            var body = new { host = group.Key, key, keyLocation = $"{home}/{key}.txt", urlList = group.ToList() };
            NotifyOutcome outcome;
            try
            {
                using var response = await client.PostAsJsonAsync(endpoint, body, ct);
                outcome = NotifyOutcome.Of((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                outcome = NotifyOutcome.TryLater(null, "The call failed: " + e.Message);
            }
            answers.Add($"{group.Key}: {outcome.Answer}");
            status = outcome.Status ?? status;
            if (!outcome.Ok && (worst is null || (outcome.Retry && !worst.Retry))) worst = outcome;
        }
        var text = string.Join(" | ", answers);
        return worst is null ? NotifyOutcome.Taken(status, text) : worst with { Answer = text };
    }
}

/// <summary>
/// The IndexNow key file: <c>/{key}.txt</c> holds the key. Site forwards it like the other crawl files; it answers only for
/// the tenant's own key and only while IndexNow is on.
/// </summary>
/// <remarks>
/// It takes the service provider, not the reader: the reader lists the site files (for their sitemap addresses) and this
/// is one of them, so asking for the reader in the constructor makes a cycle that overflows the module's scope.
/// </remarks>
public sealed class IndexNowKeyFile(IServiceProvider services) : Site.ISiteFile
{
    private NotifySettingsReader Reader => services.GetRequiredService<NotifySettingsReader>();

    public bool Serves(string path) => System.Text.RegularExpressions.Regex.IsMatch(path, "^[0-9a-f]{32}\\.txt$");

    public async Task<Site.SiteFile?> ServeAsync(Site.SiteRequest request, CancellationToken ct)
    {
        var key = await Reader.IndexNowKeyAsync(ct);
        return key is not null && request.Path == key + ".txt" ? new Site.SiteFile("text/plain; charset=utf-8", key, 3600) : null;
    }
}
