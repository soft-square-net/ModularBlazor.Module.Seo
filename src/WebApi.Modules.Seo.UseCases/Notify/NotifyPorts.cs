using soft.square.net.WebApi.Modules.Seo.Core.Notify;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

/// <summary>
/// Keeps the notification secrets (the Google service account's key, the IndexNow key) outside the module's tables: the
/// platform's secret vault holds them and gives back a reference. Write-only: nothing returns a secret to a caller.
/// </summary>
public interface INotifySecrets
{
    /// <summary>Keeps <paramref name="secret"/> for the tenant's <paramref name="subject"/> and returns the reference to save.</summary>
    Task<string> StoreAsync(string tenantId, string subject, string secret, CancellationToken ct);

    /// <summary>The secret behind <paramref name="reference"/>, for the call to the engine only; null when it can no longer be read (the key ring was lost).</summary>
    Task<string?> RevealAsync(string tenantId, string subject, string reference, CancellationToken ct);

    Task DeleteAsync(string tenantId, string subject, string reference, CancellationToken ct);
}

/// <summary>What an engine is asked to send: one notification, the tenant's settings, and the site's addresses.</summary>
/// <param name="Settings">The tenant's settings.</param>
/// <param name="Batch">The notification.</param>
/// <param name="TenantId">The tenant (the secrets' scope).</param>
/// <param name="SiteBase">The site's address without a trailing slash.</param>
/// <param name="Updated">The changed addresses, absolute.</param>
/// <param name="Deleted">The taken-down addresses, absolute.</param>
/// <param name="Sitemaps">The site's sitemaps, absolute (the sitemap index and the news sitemap).</param>
public sealed record NotifyRequest(NotifySettings Settings, NotifyBatch Batch, string TenantId, string SiteBase,
    IReadOnlyList<string> Updated, IReadOnlyList<string> Deleted, IReadOnlyList<string> Sitemaps);

/// <summary>What an engine answered.</summary>
/// <param name="Ok">The engine took it.</param>
/// <param name="Retry">When not <paramref name="Ok"/>: worth trying again later (a network failure, 429, 5xx); false for a refusal.</param>
/// <param name="Status">The HTTP status, when it answered.</param>
/// <param name="Answer">What to write in the log.</param>
public sealed record NotifyOutcome(bool Ok, bool Retry, int? Status, string Answer)
{
    public static NotifyOutcome Taken(int status, string answer) => new(true, false, status, answer);

    public static NotifyOutcome Refused(int? status, string answer) => new(false, false, status, answer);

    public static NotifyOutcome TryLater(int? status, string answer) => new(false, true, status, answer);

    /// <summary>The outcome of an HTTP answer: 2xx taken, 408/429/5xx later, any other refused.</summary>
    public static NotifyOutcome Of(int status, string body)
    {
        var text = $"HTTP {status}" + (string.IsNullOrWhiteSpace(body) ? "" : ": " + Short(body));
        return status is >= 200 and < 300 ? Taken(status, text)
            : status is 408 or 429 or >= 500 ? TryLater(status, text)
            : Refused(status, text);
    }

    public static string Short(string text)
    {
        var line = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return line.Length <= 300 ? line : line[..300] + "…";
    }
}

/// <summary>A way to tell one search engine; the sender asks the one named by the notification.</summary>
public interface INotifyEngine
{
    /// <summary>One of <see cref="NotifyEngines"/>.</summary>
    string Name { get; }

    /// <summary>Sends the notification. Never throws for an engine's failure: it answers a <see cref="NotifyOutcome"/>.</summary>
    Task<NotifyOutcome> SendAsync(NotifyRequest request, CancellationToken ct);
}
