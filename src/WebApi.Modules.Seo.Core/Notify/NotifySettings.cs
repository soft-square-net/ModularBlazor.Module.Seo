namespace soft.square.net.WebApi.Modules.Seo.Core.Notify;

/// <summary>The search engines the module tells about a changed post.</summary>
public static class NotifyEngines
{
    /// <summary>IndexNow (Bing, Yandex, Naver, Seznam, Yep): the changed addresses, with a key file on the site.</summary>
    public const string IndexNow = "indexnow";

    /// <summary>
    /// Google's Search Console API: submits the site's sitemap and news sitemap again. It is the supported way to tell
    /// Google a sitemap changed (the old ping address was retired in 2023); it does not index single pages at once.
    /// </summary>
    public const string SearchConsole = "searchconsole";

    /// <summary>
    /// Google's Indexing API: addresses one by one. Google allows it only for job posting and livestream (broadcast event)
    /// pages; off by default, and the tenant answers for using it.
    /// </summary>
    public const string IndexingApi = "indexingapi";

    public static IReadOnlyList<string> All { get; } = [IndexNow, SearchConsole, IndexingApi];
}

/// <summary>
/// The tenant's one set of notification settings: whether the module tells search engines when a post changes, which
/// engines, and what they need. Secrets (the Google service account's key, the IndexNow key) are never kept here: only the
/// reference the platform's secret vault gave back (write-only: no endpoint returns a secret).
/// </summary>
public sealed class NotifySettings : AggregateRoot<int>, ITenantOwned
{
    public const int MaxDebounceSeconds = 3600;
    public const int DefaultDebounceSeconds = 60;
    public const int UrlMaxLength = 500;
    public const int RefMaxLength = 4000;

    public string TenantId { get; set; } = "";

    /// <summary>Master switch. Off: nothing is sent (the sitemaps are still refreshed the moment a post changes).</summary>
    public bool Enabled { get; private set; }

    /// <summary>
    /// Edits of the same post (or burst of posts) within this many seconds go out as one notification: the first change
    /// starts the wait, later ones join it.
    /// </summary>
    public int DebounceSeconds { get; private set; } = DefaultDebounceSeconds;

    /// <summary>The site's public address (<c>https://news.example.com</c>) the notifications name; empty: the publication profile's primary host.</summary>
    public string? SiteUrl { get; private set; }

    public bool IndexNow { get; private set; }

    /// <summary>The IndexNow endpoint; empty: <see cref="DefaultIndexNowEndpoint"/>.</summary>
    public string? IndexNowEndpoint { get; private set; }

    public const string DefaultIndexNowEndpoint = "https://api.indexnow.org/indexnow";

    /// <summary>The vault reference of the IndexNow key; null until the first save with IndexNow on.</summary>
    public string? IndexNowKeyRef { get; private set; }

    public bool SearchConsole { get; private set; }

    /// <summary>The Search Console property: <c>https://news.example.com/</c> or <c>sc-domain:example.com</c>; empty: the site address.</summary>
    public string? SearchConsoleProperty { get; private set; }

    public bool IndexingApi { get; private set; }

    /// <summary>The vault reference of the Google service account's JSON key (Search Console and Indexing API).</summary>
    public string? GoogleCredentialRef { get; private set; }

    /// <summary>The service account's e-mail (not a secret): shown so the tenant can add it as an owner in Search Console.</summary>
    public string? GoogleAccount { get; private set; }

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The engines switched on.</summary>
    public IReadOnlyList<string> EnabledEngines => [.. NotifyEngines.All.Where(IsOn)];

    public bool IsOn(string engine) => engine switch
    {
        NotifyEngines.IndexNow => IndexNow,
        NotifyEngines.SearchConsole => SearchConsole,
        NotifyEngines.IndexingApi => IndexingApi,
        _ => false
    };

    public void Change(bool enabled, int debounceSeconds, string? siteUrl, bool indexNow, string? indexNowEndpoint, bool searchConsole,
        string? searchConsoleProperty, bool indexingApi, string savedBy, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(savedBy)) throw new DomainException("Settings need who saved them.");
        if (debounceSeconds is < 0 or > MaxDebounceSeconds)
            throw new DomainException($"The wait before sending is between 0 and {MaxDebounceSeconds} seconds.");
        SiteUrl = Address(siteUrl, "The site's address");
        IndexNowEndpoint = Address(indexNowEndpoint, "The IndexNow endpoint");
        SearchConsoleProperty = Property(searchConsoleProperty);
        Enabled = enabled;
        DebounceSeconds = debounceSeconds;
        IndexNow = indexNow;
        SearchConsole = searchConsole;
        IndexingApi = indexingApi;
        UpdatedBy = savedBy;
        UpdatedAt = now;
    }

    public void SetIndexNowKey(string? reference) => IndexNowKeyRef = reference;

    public void SetGoogleCredential(string? reference, string? account)
    {
        GoogleCredentialRef = reference;
        GoogleAccount = account;
    }

    /// <summary>An http(s) address without a path's end slash, or null when empty.</summary>
    public static string? Address(string? text, string what)
    {
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > UrlMaxLength || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
            || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new DomainException($"{what} must be an http(s) address, such as https://news.example.com.");
        return value.TrimEnd('/');
    }

    private static string? Property(string? text)
    {
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > UrlMaxLength || value.Any(char.IsWhiteSpace))
            throw new DomainException("The Search Console property is an address (https://news.example.com/) or sc-domain:example.com.");
        if (!value.StartsWith("sc-domain:", StringComparison.Ordinal)) Address(value, "The Search Console property");
        return value;
    }
}
