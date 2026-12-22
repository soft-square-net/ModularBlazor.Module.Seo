using System.Text.Json;
using Microsoft.Extensions.Logging;
using soft.square.net.Content.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

/// <summary>
/// What Content's publication events do to the search engines. For every change of a post, at once: the sitemaps and the
/// news sitemap are made again from Content's lists (so a crawler that asks gets the new <c>lastmod</c>), and, when the tenant
/// switched notifications on, the post's addresses join the waiting notification of each engine, or start one that is
/// sent after the tenant's wait (the debounce: a burst of edits is one call). The sending is the background job's
/// (<see cref="NotifySender"/>); a failure there never touches the event.
/// </summary>
public sealed class NotifyRecorder(IRepository<NotifySettings> settings, IRepository<NotifyBatch> batches, SiteCacheEpochs epochs,
    ITenantContext tenant, PolicyReader policies, TimeProvider clock, ILogger<NotifyRecorder> log)
{
    /// <summary>The addresses a publication changes, each with its language: its live addresses, its canonical one, and the older ones that redirect to it now.</summary>
    public static IReadOnlyList<(string? Culture, string Path)> UpdatedPaths(PostPublication p)
    {
        var paths = new List<(string? Culture, string Path)>();
        foreach (var a in p.Addresses ?? []) paths.Add((a.Culture, a.Path));
        if (paths.Count == 0 && !string.IsNullOrWhiteSpace(p.Permalink)) paths.Add((null, p.Permalink));
        foreach (var a in p.RedirectsFrom ?? []) paths.Add((a.Culture, a.Path));
        return Clean(paths);
    }

    /// <summary>The addresses a takedown makes gone.</summary>
    public static IReadOnlyList<(string? Culture, string Path)> GonePaths(PostUnpublished p)
    {
        var paths = (p.Addresses ?? []).Select(a => (a.Culture, a.Path)).ToList();
        if (!string.IsNullOrWhiteSpace(p.Permalink)) paths.Add((null, p.Permalink));
        return Clean(paths);
    }

    public static string ReasonOf(PostPublication p) =>
        (p.RedirectsFrom?.Count ?? 0) > 0 ? $"post {p.PostId} changed its address"
        : p.Change == PostPublicationChanges.Published ? $"post {p.PostId} published"
        : $"post {p.PostId} updated";

    private static List<(string? Culture, string Path)> Clean(IEnumerable<(string? Culture, string Path)> paths) =>
        [.. paths.Where(p => !string.IsNullOrWhiteSpace(p.Path)).Select(p => (p.Culture, Path: p.Path.Trim()))
            .DistinctBy(p => p.Path, StringComparer.Ordinal)];

    public async Task RecordAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Data.ValueKind != JsonValueKind.Object) return;
        IReadOnlyList<(string? Culture, string Path)> updated = [], gone = [];
        string reason;
        switch (envelope.Type)
        {
            case ContentEventTypes.PostPublished or ContentEventTypes.PostUpdated:
                var published = envelope.DataAs<PostPublication>();
                if (published.PostId <= 0) return;
                (updated, reason) = (UpdatedPaths(published), ReasonOf(published));
                break;
            case ContentEventTypes.PostUnpublished:
                var removed = envelope.DataAs<PostUnpublished>();
                if (removed.PostId <= 0) return;
                (gone, reason) = (GonePaths(removed), $"post {removed.PostId} taken down");
                break;
            default:
                return;
        }

        // The sitemaps follow at once, whatever the notifications' settings.
        epochs.Raise(tenant.TenantId ?? "");

        var current = await settings.FirstOrDefaultAsync(new NotifySettingsSpec(), ct);
        if (current is not { Enabled: true } || (updated.Count == 0 && gone.Count == 0)) return;
        var policy = (await policies.CurrentAsync(ct)).Policy;
        IReadOnlyList<string> updatedAddresses = [.. updated.Select(a => NotifySettingsReader.Qualify(current, policy, tenant.Tenant, a.Culture, a.Path))],
            goneAddresses = [.. gone.Select(a => NotifySettingsReader.Qualify(current, policy, tenant.Tenant, a.Culture, a.Path))];
        var now = clock.GetUtcNow();
        foreach (var engine in current.EnabledEngines)
        {
            if (await batches.FirstOrDefaultAsync(new WaitingBatchSpec(engine), ct) is { } waiting && waiting.Add(updatedAddresses, goneAddresses, reason))
            {
                await batches.UpdateAsync(waiting, ct);
                continue;
            }
            var batch = new NotifyBatch(engine, NotifyTriggers.Event, now, now.AddSeconds(current.DebounceSeconds));
            batch.Add(updatedAddresses, goneAddresses, reason);
            await batches.AddAsync(batch, ct);
        }
        log.LogDebug("Search engines: {Reason}; {Engines} will be told after {Wait}s", reason, string.Join(",", current.EnabledEngines), current.DebounceSeconds);
    }
}

/// <summary>Content's publication events, handed to <see cref="NotifyRecorder"/> (the same patterns as the link graph's: <see cref="SeoEvents.Subscriptions"/>).</summary>
public sealed class NotifyEventHandler(NotifyRecorder recorder) : IIntegrationEventHandler
{
    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct) => recorder.RecordAsync(envelope, ct);
}
