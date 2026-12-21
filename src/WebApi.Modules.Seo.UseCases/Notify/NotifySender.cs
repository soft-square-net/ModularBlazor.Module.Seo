using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

/// <summary>
/// Sends the notifications that are due (the background job's work, and "Send now"): for each, the engine named in it is
/// asked, and its answer is written on the notification. A network failure, 429 or 5xx is tried again after 1, 5, 15 and 60
/// minutes, five times in all; a refusal is not (the log says why). Notifications of an engine or a tenant that switched off
/// are skipped, not sent.
/// </summary>
public sealed class NotifySender(IRepository<NotifyBatch> batches, NotifySettingsReader reader, IEnumerable<INotifyEngine> engines,
    TimeProvider clock, ILogger<NotifySender> log)
{
    /// <summary>The most notifications one run sends.</summary>
    public const int BatchSize = 20;

    /// <summary>Sends every due notification; the ones it handled.</summary>
    public async Task<IReadOnlyList<NotifyBatch>> RunDueAsync(CancellationToken ct)
    {
        var due = await batches.ListAsync(new DueBatchesSpec(clock.GetUtcNow(), BatchSize), ct);
        if (due.Count == 0) return [];
        var settings = await reader.CurrentAsync(ct);
        var done = new List<NotifyBatch>();
        foreach (var batch in due)
        {
            await SendOneAsync(batch, settings, ct);
            done.Add(batch);
        }
        return done;
    }

    public async Task SendOneAsync(NotifyBatch batch, NotifySettings? settings, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (settings is not { Enabled: true } || !settings.IsOn(batch.Engine))
        {
            batch.Skip("Notifications to this engine were switched off before it was sent.", now);
        }
        else if (engines.FirstOrDefault(e => e.Name == batch.Engine) is not { } engine)
        {
            batch.Failure(null, $"This module has no engine '{batch.Engine}'.", retry: false, now);
        }
        else if (await reader.SiteBaseAsync(settings, ct) is not { } siteBase)
        {
            batch.Failure(null, "The site's address is not known: set it on the Search engines page, or set the publication profile's host.", retry: false, now);
        }
        else
        {
            var request = new NotifyRequest(settings, batch, batch.TenantId, siteBase,
                [.. batch.UpdatedUrls.Select(u => NotifySettingsReader.Absolute(siteBase, u))],
                [.. batch.DeletedUrls.Select(u => NotifySettingsReader.Absolute(siteBase, u))], reader.Sitemaps(siteBase));
            NotifyOutcome outcome;
            try
            {
                outcome = await engine.SendAsync(request, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Search engines: {Engine} failed for notification {Batch}", batch.Engine, batch.Id);
                outcome = NotifyOutcome.TryLater(null, "The call failed: " + e.GetType().Name);
            }
            if (outcome.Ok) batch.Sent(outcome.Status, outcome.Answer, now);
            else batch.Failure(outcome.Status, outcome.Answer, outcome.Retry, now);
            log.LogInformation("Search engines: {Engine} notification {Batch} is {State} ({Status})", batch.Engine, batch.Id, batch.State, outcome.Status);
        }
        await batches.UpdateAsync(batch, ct);
    }
}
