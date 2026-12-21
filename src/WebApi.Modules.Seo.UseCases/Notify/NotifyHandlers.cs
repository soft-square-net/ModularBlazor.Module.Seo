using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

/// <summary>The tenant's notification settings as the Search engines page shows them. No secret is in here: only whether one is kept.</summary>
public sealed record NotifySettingsDto(bool Enabled, int DebounceSeconds, string? SiteUrl, bool IndexNow, string? IndexNowEndpoint,
    bool HasIndexNowKey, string? IndexNowKeyFile, bool SearchConsole, string? SearchConsoleProperty, bool IndexingApi, bool HasGoogleCredential,
    string? GoogleAccount, string? SiteBase, IReadOnlyList<string> Sitemaps, string UpdatedBy, DateTimeOffset? UpdatedAt);

/// <summary>What the tenant saves. The Google key is write-only: leave <paramref name="GoogleCredentialJson"/> out to keep the saved one.</summary>
/// <param name="Enabled">Master switch.</param>
/// <param name="DebounceSeconds">How long a change waits for others before it is sent (0 to 3600).</param>
/// <param name="SiteUrl">The site's public address; empty: the publication profile's primary host.</param>
/// <param name="IndexNow">Tell IndexNow engines (Bing, Yandex, Naver, Seznam, Yep).</param>
/// <param name="IndexNowEndpoint">The IndexNow endpoint; empty: api.indexnow.org.</param>
/// <param name="SearchConsole">Submit the sitemaps through Google's Search Console API.</param>
/// <param name="SearchConsoleProperty">The property (https://news.example.com/ or sc-domain:example.com); empty: the site address.</param>
/// <param name="IndexingApi">Use Google's Indexing API (only for job posting and livestream pages).</param>
/// <param name="GoogleCredentialJson">A new Google service account key (the JSON file's text); null keeps the saved key.</param>
/// <param name="ClearGoogleCredential">Forget the saved Google key.</param>
public sealed record NotifySettingsInput(bool Enabled, int DebounceSeconds, string? SiteUrl, bool IndexNow, string? IndexNowEndpoint,
    bool SearchConsole, string? SearchConsoleProperty, bool IndexingApi, string? GoogleCredentialJson, bool ClearGoogleCredential);

/// <summary>One line of the log.</summary>
public sealed record NotifyBatchDto(int Id, string Engine, string Trigger, string State, string Reason, IReadOnlyList<string> Updated,
    IReadOnlyList<string> Deleted, DateTimeOffset CreatedAt, DateTimeOffset DueAt, DateTimeOffset? AttemptedAt, int Attempts, int? HttpStatus, string? Answer)
{
    public static NotifyBatchDto Of(NotifyBatch b) => new(b.Id, b.Engine, b.Trigger, b.State, b.Reason, b.UpdatedUrls, b.DeletedUrls, b.CreatedAt,
        b.DueAt, b.AttemptedAt, b.Attempts, b.HttpStatus, b.Answer);
}

public sealed record NotifyLogPage(IReadOnlyList<NotifyBatchDto> Items, int Page, int PageSize, int Total);

/// <summary>What "Send now" did.</summary>
public sealed record SendNowResult(IReadOnlyList<NotifyBatchDto> Sent);

/// <summary>What "Send now" is asked to do.</summary>
/// <param name="BatchId">Send this notification again at once (a failed or skipped one starts over); null: send what is waiting.</param>
/// <param name="Sitemaps">Also submit the sitemaps to Google now (needs Search Console on).</param>
public sealed record SendNowInput(int? BatchId, bool Sitemaps);

public sealed record GetNotifySettingsQuery : IQuery<Result<NotifySettingsDto>>;

public sealed record SaveNotifySettingsCommand(NotifySettingsInput Settings) : ICommand<Result<NotifySettingsDto>>;

public sealed record ListNotifyLogQuery(string? State, int Page = 1, int PageSize = 50) : IQuery<Result<NotifyLogPage>>;

public sealed record SendNowCommand(SendNowInput Input) : ICommand<Result<SendNowResult>>;

/// <summary>The Search engines page's use cases. Reading and changing need <c>seo.notify</c> (the endpoints check it).</summary>
public sealed class NotifyHandlers(IRepository<NotifySettings> settings, IRepository<NotifyBatch> batches, NotifySettingsReader reader,
    NotifySender sender, INotifySecrets secrets, IAccessScopes access, ITenantContext tenant, IOptions<SeoOptions> options, TimeProvider clock) :
    IQueryHandler<GetNotifySettingsQuery, Result<NotifySettingsDto>>,
    ICommandHandler<SaveNotifySettingsCommand, Result<NotifySettingsDto>>,
    IQueryHandler<ListNotifyLogQuery, Result<NotifyLogPage>>,
    ICommandHandler<SendNowCommand, Result<SendNowResult>>
{
    private string TenantId => tenant.TenantId ?? "";

    public async ValueTask<Result<NotifySettingsDto>> Handle(GetNotifySettingsQuery query, CancellationToken ct) =>
        await DtoAsync(await reader.CurrentAsync(ct), ct);

    public async ValueTask<Result<NotifySettingsDto>> Handle(SaveNotifySettingsCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<NotifySettingsDto>.Unauthorized(Texts.T("Sign in first."));
        if (command.Settings is not { } input) return Result<NotifySettingsDto>.Invalid(new ValidationError(Texts.T("Send the settings.")));

        var current = await reader.CurrentAsync(ct);
        var isNew = current is null;
        current ??= new NotifySettings();
        try
        {
            current.Change(input.Enabled, input.DebounceSeconds, input.SiteUrl, input.IndexNow, input.IndexNowEndpoint, input.SearchConsole,
                input.SearchConsoleProperty, input.IndexingApi, me, clock.GetUtcNow());
        }
        catch (DomainException e) { return Result<NotifySettingsDto>.Invalid(new ValidationError(Texts.T(e.Message))); }

        // The Google key: write-only. A new one replaces the saved one; clearing forgets it.
        if (input.ClearGoogleCredential && current.GoogleCredentialRef is { } old)
        {
            await secrets.DeleteAsync(TenantId, NotifyHandlersSubjects.Google, old, ct);
            current.SetGoogleCredential(null, null);
        }
        if (!string.IsNullOrWhiteSpace(input.GoogleCredentialJson))
        {
            if (GoogleServiceAccount.Parse(input.GoogleCredentialJson, out var problem) is not { } account)
                return Result<NotifySettingsDto>.Invalid(new ValidationError(Texts.T(problem ?? "The service account key could not be read.")));
            if (current.GoogleCredentialRef is { } previous) await secrets.DeleteAsync(TenantId, NotifyHandlersSubjects.Google, previous, ct);
            current.SetGoogleCredential(await secrets.StoreAsync(TenantId, NotifyHandlersSubjects.Google, input.GoogleCredentialJson, ct), account.Email);
        }
        if ((current.SearchConsole || current.IndexingApi) && current.GoogleCredentialRef is null)
            return Result<NotifySettingsDto>.Invalid(new ValidationError(Texts.T("Google needs a service account key: paste the JSON file Google gave you.")));

        // IndexNow's key is made here (32 hex characters) and kept as a secret; the site serves it as /{key}.txt.
        if (current.IndexNow && current.IndexNowKeyRef is null)
            current.SetIndexNowKey(await secrets.StoreAsync(TenantId, NotifySettingsReader.IndexNowSubject, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), ct));

        if (isNew) await settings.AddAsync(current, ct);
        else await settings.UpdateAsync(current, ct);
        return await DtoAsync(current, ct);
    }

    public async ValueTask<Result<NotifyLogPage>> Handle(ListNotifyLogQuery query, CancellationToken ct)
    {
        var max = options.Value.MaxPageSize;
        if (query.Page < 1 || query.PageSize < 1 || query.PageSize > max)
            return Result<NotifyLogPage>.Invalid(new ValidationError(Texts.T("page starts at 1, pageSize is between 1 and {0}.", max)));
        var total = await batches.CountAsync(new NotifyLogSpec(query.State), ct);
        var items = await batches.ListAsync(new NotifyLogSpec(query.State, (query.Page - 1) * query.PageSize, query.PageSize), ct);
        return new NotifyLogPage([.. items.Select(NotifyBatchDto.Of)], query.Page, query.PageSize, total);
    }

    public async ValueTask<Result<SendNowResult>> Handle(SendNowCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result<SendNowResult>.Unauthorized(Texts.T("Sign in first."));
        var input = command.Input ?? new SendNowInput(null, false);
        var current = await reader.CurrentAsync(ct);
        var now = clock.GetUtcNow();
        if (input.BatchId is { } id)
        {
            if (await batches.GetByIdAsync(id, ct) is not { } batch) return Result<SendNowResult>.NotFound(Texts.T("There is no notification {0}.", id));
            batch.SendNow(now);
            await batches.UpdateAsync(batch, ct);
        }
        if (input.Sitemaps)
        {
            if (current is not { Enabled: true, SearchConsole: true })
                return Result<SendNowResult>.Invalid(new ValidationError(Texts.T("Switch notifications and Search Console on to submit the sitemaps.")));
            var batch = new NotifyBatch(NotifyEngines.SearchConsole, NotifyTriggers.Manual, now, now);
            batch.Add([], [], "sitemaps submitted by hand");
            await batches.AddAsync(batch, ct);
        }
        // Whatever is waiting goes now, not at its time.
        foreach (var waiting in await batches.ListAsync(new NotifyLogSpec(NotifyStates.Pending), ct))
            if (waiting.DueAt > now) { waiting.SendNow(now); await batches.UpdateAsync(waiting, ct); }
        var sent = await sender.RunDueAsync(ct);
        return new SendNowResult([.. sent.Select(NotifyBatchDto.Of)]);
    }

    private async Task<NotifySettingsDto> DtoAsync(NotifySettings? s, CancellationToken ct)
    {
        var siteBase = await reader.SiteBaseAsync(s, ct);
        var key = s is { IndexNow: true } ? await reader.IndexNowKeyAsync(ct) : null;
        return s is null
            ? new NotifySettingsDto(false, NotifySettings.DefaultDebounceSeconds, null, false, null, false, null, false, null, false, false, null,
                siteBase, siteBase is null ? [] : reader.Sitemaps(siteBase), "", null)
            : new NotifySettingsDto(s.Enabled, s.DebounceSeconds, s.SiteUrl, s.IndexNow, s.IndexNowEndpoint, s.IndexNowKeyRef is not null,
                key is null || siteBase is null ? null : $"{siteBase}/{key}.txt", s.SearchConsole, s.SearchConsoleProperty, s.IndexingApi,
                s.GoogleCredentialRef is not null, s.GoogleAccount, siteBase, siteBase is null ? [] : reader.Sitemaps(siteBase), s.UpdatedBy, s.UpdatedAt);
    }
}
