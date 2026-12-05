using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using soft.square.net.Content.Contracts;
using soft.square.net.WebApi.Contracts.Cdn;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Site;

/// <summary>
/// A number per tenant that is part of every key <see cref="SiteCatalog"/> caches: raising it makes the next sitemap and
/// feed read Content's lists again. One per process: other replicas keep what they have until it expires
/// (<see cref="SiteCatalog.Lifetime"/> at most).
/// </summary>
public sealed class SiteCacheEpochs
{
    private readonly ConcurrentDictionary<string, int> _epochs = new(StringComparer.Ordinal);

    public int Of(string tenant) => _epochs.GetValueOrDefault(tenant);

    public void Raise(string tenant) => _epochs.AddOrUpdate(tenant, 1, (_, epoch) => epoch + 1);
}

/// <summary>
/// A file was withdrawn from a live post (<c>content.post-updated.v1</c> with change <c>asset-withdrawn</c>, MD3): the
/// sitemaps and feeds are made again, from Content's lists that no longer name the file, and a CDN, when one is
/// installed (<see cref="ICdnCache"/>; none by default), is purged hard of the post's tag. A purge that fails throws, so
/// the event is delivered again: a takedown must not be dropped.
/// </summary>
public sealed class WithdrawnAssetHandler(SiteCacheEpochs epochs, ITenantContext tenant, IServiceProvider services,
    ILogger<WithdrawnAssetHandler> log) : IIntegrationEventHandler
{
    /// <summary>Content's change kind (Content.Contracts' <c>PostPublicationChanges.AssetWithdrawn</c>).</summary>
    public const string Change = "asset-withdrawn";

    /// <summary>The CDN cache tag of a post's answers.</summary>
    public static string PostTag(int postId) => FormattableString.Invariant($"post-{postId}");

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Type != ContentEventTypes.PostUpdated || envelope.Data.ValueKind != System.Text.Json.JsonValueKind.Object) return;
        var published = envelope.DataAs<PostPublication>();
        if (published.Change != Change || published.PostId <= 0) return;

        epochs.Raise(tenant.TenantId ?? "");

        if (services.GetService<ICdnCache>() is not { } cdn) return;
        var outcome = await cdn.PurgeAsync(new CdnPurgeRequest([PostTag(published.PostId)]) { Hard = true }, ct);
        if (outcome == CdnPurgeOutcome.Failed)
            throw new InvalidOperationException($"The CDN could not be purged of post {published.PostId}, whose file was withdrawn; the event is tried again.");
        if (outcome == CdnPurgeOutcome.Purged) log.LogInformation("Purged the CDN of post {Post}: a file of it was withdrawn", published.PostId);
    }
}
