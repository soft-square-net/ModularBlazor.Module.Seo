using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Site;

/// <summary>A post's address in one language, as Content's lists give it (<c>/ar/news/…</c>).</summary>
public sealed record SiteAddress(string? Culture, string Path);

/// <summary>A post's lead image in a list: its Storage file, the address of its largest rendition (null when not public), its size, its alternative text.</summary>
public sealed record SiteListImage(string FileId, string? Url, int Width, int Height, string? Alt);

/// <summary>
/// One post of Content's public lists (<c>GET /api/content/public/lists/{language}…</c>, wave 9a), in the list's language:
/// what a sitemap and a feed need of it.
/// </summary>
/// <param name="FirstPublishedAt">When it first went live: the date it is listed by (newest first), the sitemap's month and news window.</param>
/// <param name="UpdatedAt">When what readers get last changed: <c>lastmod</c>, a feed entry's <c>updated</c>.</param>
/// <param name="Path">Its address in the list's language.</param>
/// <param name="Addresses">Its address in each of its languages, its own language first.</param>
/// <param name="CanonicalElsewhere">Its canonical address is not its own: left out of the sitemaps.</param>
public sealed record SiteListItem(string PublicId, string PostKind, string Title, string? Summary, SiteListImage? LeadImage,
    DateTimeOffset FirstPublishedAt, DateTimeOffset PublishedAt, DateTimeOffset UpdatedAt, string Path, IReadOnlyList<SiteAddress>? Addresses,
    bool NoIndex, string? Canonical, bool CanonicalElsewhere);

/// <summary>The section term or concept a list is about, in the list's language (its slug is the same in every language today).</summary>
public sealed record SiteListSubject(string Id, string Name, string Slug, string? Description, string? NameLanguage);

/// <summary>A page of a public list: how many posts it has in all, what it is about, and this page's posts, newest first.</summary>
public sealed record SiteListPage(string Language, int Page, int PageSize, int Total, SiteListSubject? Term, SiteListSubject? Concept,
    IReadOnlyList<SiteListItem> Items);

/// <summary>Which list: every post, a section term's, or a concept's.</summary>
public enum SiteListKind { All, Term, Concept }

/// <summary>A page of one list in a language; <paramref name="Subject"/> is the term's or concept's id or slug.</summary>
public sealed record SiteListQuery(string Language, SiteListKind Kind = SiteListKind.All, string? Subject = null, int Page = 1,
    int PageSize = SiteCatalog.ListPageSize);

/// <summary>A post kind with a list page (<c>GET /api/content/public/kinds</c>), at <c>/{language}/{UrlPrefix}</c>.</summary>
public sealed record SiteListKindPage(string Key, string UrlPrefix);

/// <summary>
/// Content's public lists, anonymous, with the request's tenant (Infrastructure: through the gateway). Null when the
/// term or concept does not exist (404). Throws <see cref="SiteListsUnavailableException"/> when Content cannot be asked.
/// </summary>
public interface ISiteLists
{
    Task<SiteListPage?> PageAsync(SiteListQuery query, CancellationToken ct);

    /// <summary>The post kinds that have a list page; none where Content has no such route.</summary>
    Task<IReadOnlyList<SiteListKindPage>> KindsAsync(CancellationToken ct);
}

/// <summary>Content (or Taxonomies or Keywords behind it) did not answer: the file answers 503 and Site keeps what it has.</summary>
public sealed class SiteListsUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A page of the published tournaments' ids, newest first, and how many there are in all.</summary>
public sealed record SiteTournamentPage(int Total, IReadOnlyList<int> Ids);

/// <summary>
/// Module.Tournament's public list (<c>GET /api/tournament/public/tournaments</c>), anonymous, with the request's tenant
/// (Infrastructure: through the gateway). A tenant without the module has none. Throws <see cref="SiteListsUnavailableException"/>
/// when the module cannot be asked.
/// </summary>
public interface ISiteTournaments
{
    Task<SiteTournamentPage> PageAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>A page of the published tournaments (newest first) with the numbers of their matches that have a page of their own; none when the module has no such list.</summary>
    Task<SiteMatchPage> MatchesPageAsync(int page, int pageSize, CancellationToken ct) => Task.FromResult(new SiteMatchPage(0, []));
}

/// <summary>A tournament's id, the numbers of its matches that have a page and the ids of its teams (each has a team page; none when the Tournament does not say).</summary>
public sealed record SiteTournamentMatches(int Id, IReadOnlyList<int> Numbers, IReadOnlyList<int>? Teams = null);

/// <summary>A page of tournaments with their match numbers, and how many tournaments there are in all.</summary>
public sealed record SiteMatchPage(int Total, IReadOnlyList<SiteTournamentMatches> Items);

/// <summary>One listing on the market: its id and when it last changed.</summary>
public sealed record SiteListingEntry(int Id, DateTimeOffset? ModifiedAt);

/// <summary>A page of the listings on the market (oldest first), and how many there are in all.</summary>
public sealed record SiteListingPage(int Total, IReadOnlyList<SiteListingEntry> Items);

/// <summary>
/// Module.RealEstate's public feed (<c>GET /api/realestate/public/listings</c>), anonymous, with the request's tenant
/// (Infrastructure: through the gateway). A tenant without the module has none. Throws <see cref="SiteListsUnavailableException"/>
/// when the module cannot be asked.
/// </summary>
public interface ISiteListings
{
    Task<SiteListingPage> PageAsync(int page, int pageSize, CancellationToken ct);
}

/// <summary>A section or tag page the sitemaps list: its term or concept, and when its newest post first went live.</summary>
public sealed record SiteSubjectPage(string Id, string Name, string Slug, string? Description, DateTimeOffset Newest);

/// <summary>
/// What the crawl files are made of, read from Content's public lists and kept per tenant (the sitemaps five minutes, the
/// news sitemap one), so a crawler reading the index and its parts one after the other costs one pass over the lists.
/// <list type="bullet">
/// <item><b>Posts</b>: every page of a language's list (<see cref="ListPageSize"/> at a time, at most
/// <see cref="SeoOptions.SitemapMaxPosts"/>).</item>
/// <item><b>Sections</b>: the link graph's sections (posts' primary categories), whose Taxonomies term is read from
/// Content's category ids (<c>{pressId}-{termId}</c>); each confirmed with its list, which gives its slug and name.</item>
/// <item><b>Tags</b>: the concepts posts name in the link graph, less the thin ones (<see cref="ILinkGraphStore.PostsNamingCountAsync"/>
/// under the policy's threshold, as <c>head.json</c> counts them), each confirmed with its list.</item>
/// </list>
/// </summary>
public sealed partial class SiteCatalog(ISiteLists lists, ILinkGraphStore graph, IMemoryCache cache, ITenantContext tenant, IOptions<SeoOptions> options,
    SiteCacheEpochs? epochs = null, ISiteTournaments? tournaments = null, ISiteListings? listings = null)
{
    /// <summary>The largest page Content's lists give.</summary>
    public const int ListPageSize = 100;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan NewsLifetime = TimeSpan.FromMinutes(1);

    private string Tenant => tenant.TenantId ?? "";

    /// <summary>Where the site shows tournaments (<c>/{language}/{prefix}</c>).</summary>
    public string TournamentPrefix => options.Value.Tournaments.PathPrefix;

    /// <summary>Every post live in <paramref name="language"/>, newest first.</summary>
    public Task<IReadOnlyList<SiteListItem>> PostsAsync(string language, CancellationToken ct) =>
        CachedAsync($"posts:{language}", Lifetime, () => ReadAsync(new SiteListQuery(language), options.Value.SitemapMaxPosts, null, ct));

    /// <summary>The posts that first went live in <paramref name="language"/> since <paramref name="since"/>, newest first, at most <paramref name="max"/>.</summary>
    public Task<IReadOnlyList<SiteListItem>> RecentAsync(string language, DateTimeOffset since, int max, CancellationToken ct) =>
        CachedAsync($"recent:{language}:{since.UtcTicks / TimeSpan.TicksPerMinute}:{max}", NewsLifetime,
            () => ReadAsync(new SiteListQuery(language), max, since, ct));

    /// <summary>A page of a list (the feeds' first page), kept five minutes; null when its term or concept does not exist.</summary>
    public async Task<SiteListPage?> PageAsync(SiteListQuery query, CancellationToken ct) =>
        (await CachedAsync($"page:{query.Language}:{query.Kind}:{query.Subject}:{query.Page}:{query.PageSize}", Lifetime,
            async () => new Box<SiteListPage>(await lists.PageAsync(query, ct)))).Value;

    /// <summary>The ids of the published tournaments (newest first, at most <see cref="TournamentSitemapOptions.MaxTournaments"/>); none when Module.Tournament is not there or the setting is off.</summary>
    public Task<IReadOnlyList<int>> TournamentsAsync(CancellationToken ct) =>
        CachedAsync("tournaments", Lifetime, async () =>
        {
            var settings = options.Value.Tournaments;
            var ids = new List<int>();
            if (tournaments is null || !settings.Enabled) return (IReadOnlyList<int>)ids;
            for (var page = 1; ids.Count < settings.MaxTournaments; page++)
            {
                var read = await tournaments.PageAsync(page, ListPageSize, ct);
                ids.AddRange(read.Ids);
                if (read.Ids.Count < ListPageSize || (long)page * ListPageSize >= read.Total) break;
            }
            return ids.Take(settings.MaxTournaments).ToList();
        });

    /// <summary>The match pages of the published tournaments as <c>(tournament id, match number)</c>, newest tournaments first, at most <see cref="TournamentSitemapOptions.MaxMatches"/>; none when the setting is off or Module.Tournament has no such list.</summary>
    public Task<IReadOnlyList<(int Tournament, int Number)>> TournamentMatchesAsync(CancellationToken ct) =>
        CachedAsync("tournament-matches", Lifetime, async () =>
        {
            var settings = options.Value.Tournaments;
            var found = new List<(int, int)>();
            if (tournaments is null || !settings.Enabled || !settings.IncludeMatches) return (IReadOnlyList<(int, int)>)found;
            for (var page = 1; found.Count < settings.MaxMatches; page++)
            {
                var read = await tournaments.MatchesPageAsync(page, ListPageSize, ct);
                foreach (var t in read.Items) found.AddRange(t.Numbers.Select(n => (t.Id, n)));
                if (read.Items.Count < ListPageSize || (long)page * ListPageSize >= read.Total) break;
            }
            return found.Take(settings.MaxMatches).ToList();
        });

    /// <summary>The team pages of the published tournaments as <c>(tournament id, team id)</c>, newest tournaments first, at most <see cref="TournamentSitemapOptions.MaxTeams"/>; none when the setting is off or Module.Tournament does not give team ids.</summary>
    public Task<IReadOnlyList<(int Tournament, int Team)>> TournamentTeamsAsync(CancellationToken ct) =>
        CachedAsync("tournament-teams", Lifetime, async () =>
        {
            var settings = options.Value.Tournaments;
            var found = new List<(int, int)>();
            if (tournaments is null || !settings.Enabled || !settings.IncludeTeams) return (IReadOnlyList<(int, int)>)found;
            for (var page = 1; found.Count < settings.MaxTeams; page++)
            {
                var read = await tournaments.MatchesPageAsync(page, ListPageSize, ct);
                foreach (var t in read.Items) found.AddRange((t.Teams ?? []).Select(team => (t.Id, team)));
                if (read.Items.Count < ListPageSize || (long)page * ListPageSize >= read.Total) break;
            }
            return found.Take(settings.MaxTeams).ToList();
        });

    /// <summary>Where the site shows property listings (<c>/{language}/{prefix}</c>).</summary>
    public string RealEstatePrefix => options.Value.RealEstate.PathPrefix;

    /// <summary>The listings on the market (at most <see cref="RealEstateSitemapOptions.MaxListings"/>); none when Module.RealEstate is not there or the setting is off.</summary>
    public Task<IReadOnlyList<SiteListingEntry>> ListingsAsync(CancellationToken ct) =>
        CachedAsync("listings", Lifetime, async () =>
        {
            var settings = options.Value.RealEstate;
            var items = new List<SiteListingEntry>();
            if (listings is null || !settings.Enabled) return (IReadOnlyList<SiteListingEntry>)items;
            for (var page = 1; items.Count < settings.MaxListings; page++)
            {
                var read = await listings.PageAsync(page, ListPageSize, ct);
                items.AddRange(read.Items);
                if (read.Items.Count < ListPageSize || (long)page * ListPageSize >= read.Total) break;
            }
            return items.Take(settings.MaxListings).ToList();
        });

    /// <summary>The post kinds that have a list page.</summary>
    public Task<IReadOnlyList<SiteListKindPage>> KindsAsync(CancellationToken ct) =>
        CachedAsync("kinds", Lifetime, () => lists.KindsAsync(ct));

    /// <summary>The section pages of <paramref name="language"/> that have posts, most posts first.</summary>
    public Task<IReadOnlyList<SiteSubjectPage>> SectionsAsync(string language, CancellationToken ct) =>
        CachedAsync($"sections:{language}", Lifetime, async () =>
        {
            var terms = (await graph.SectionsAsync(options.Value.SitemapMaxSections, ct)).Select(SectionTerm).OfType<string>()
                .Distinct(StringComparer.Ordinal);
            return await SubjectsAsync(language, SiteListKind.Term, terms, ct);
        });

    /// <summary>The tag pages of <paramref name="language"/> that are not thin (fewer posts than <paramref name="threshold"/>; 0: none is), most named first.</summary>
    public Task<IReadOnlyList<SiteSubjectPage>> TagsAsync(string language, int threshold, CancellationToken ct) =>
        CachedAsync($"tags:{language}:{threshold}", Lifetime, async () =>
        {
            var tags = new List<string>();
            foreach (var concept in await graph.NamedConceptsAsync(options.Value.SitemapMaxTags, ct))
            {
                var posts = await graph.PostsNamingCountAsync(concept, language, ct);
                if (posts > 0 && posts >= threshold) tags.Add(concept);
            }
            return await SubjectsAsync(language, SiteListKind.Concept, tags, ct);
        });

    /// <summary>
    /// The Taxonomies term of a Content category id: the number after the last <c>-</c> of <c>{pressId}-{termId}</c>, a
    /// number as it is; another id (a category made before terms) is tried as a term slug, and Content's list says whether
    /// it is one.
    /// </summary>
    public static string? SectionTerm(string? categoryId)
    {
        if (string.IsNullOrWhiteSpace(categoryId)) return null;
        var id = categoryId.Trim();
        return TermSuffix().Match(id) is { Success: true } m ? m.Groups[1].Value : id;
    }

    [GeneratedRegex(@"^(?:.+-)?(\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex TermSuffix();

    private async Task<IReadOnlyList<SiteSubjectPage>> SubjectsAsync(string language, SiteListKind kind, IEnumerable<string> ids, CancellationToken ct)
    {
        var pages = new List<SiteSubjectPage>();
        foreach (var id in ids)
        {
            var page = await lists.PageAsync(new SiteListQuery(language, kind, id, 1, 1), ct);
            var subject = kind == SiteListKind.Term ? page?.Term : page?.Concept;
            if (subject is null || page!.Items.Count == 0 || string.IsNullOrWhiteSpace(subject.Slug)) continue;
            if (pages.Any(p => p.Id == subject.Id)) continue;
            pages.Add(new SiteSubjectPage(subject.Id, subject.Name, subject.Slug, subject.Description, page.Items[0].FirstPublishedAt));
        }
        return pages;
    }

    /// <summary>Pages through a list, newest first, until <paramref name="max"/> posts, the list's end, or a post older than <paramref name="since"/>.</summary>
    private async Task<IReadOnlyList<SiteListItem>> ReadAsync(SiteListQuery query, int max, DateTimeOffset? since, CancellationToken ct)
    {
        var items = new List<SiteListItem>();
        for (var page = 1; items.Count < max; page++)
        {
            var read = await lists.PageAsync(query with { Page = page, PageSize = ListPageSize }, ct);
            if (read is null) break;
            foreach (var item in read.Items)
            {
                if (since is { } from && item.FirstPublishedAt < from) return items;
                items.Add(item);
                if (items.Count >= max) return items;
            }
            if (read.Items.Count < ListPageSize || (long)page * ListPageSize >= read.Total) break;
        }
        return items;
    }

    private async Task<T> CachedAsync<T>(string key, TimeSpan lifetime, Func<Task<T>> read)
    {
        var full = $"seo:site:{Tenant}:{epochs?.Of(Tenant) ?? 0}:{key}";
        if (cache.TryGetValue(full, out T? hit) && hit is not null) return hit;
        var value = await read();
        cache.Set(full, value, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime, Size = 1 });
        return value;
    }

    /// <summary>A value that may be null, kept in the cache all the same (a list that does not exist is not asked again).</summary>
    private sealed record Box<T>(T? Value) where T : class;
}

/// <summary>The site's languages and hosts as the crawl files write them.</summary>
public sealed record SiteView(PolicyDocument Policy, IReadOnlyList<string> Languages, string? PrimaryHost, IReadOnlyDictionary<string, string> Hosts)
{
    /// <summary>The site's public address (<see cref="SiteRequest.PublicBaseUrl"/>).</summary>
    public string? PublicBaseUrl { get; init; }

    /// <summary>
    /// The languages of the publication profile (lower case, in order), else <see cref="SeoOptions.SiteLanguages"/>; each
    /// language's host (its own, else the primary host).
    /// </summary>
    public static SiteView Of(SiteRequest request, SeoOptions options)
    {
        var policy = request.Policy.Policy;
        var languages = policy.Profiles.Keys.Select(k => k.Trim().ToLowerInvariant()).Where(k => k.Length > 0).Distinct().Order(StringComparer.Ordinal).ToList();
        if (languages.Count == 0)
            languages = [.. options.SiteLanguages.Select(k => k.Trim().ToLowerInvariant()).Where(k => k.Length > 0).Distinct()];
        var hosts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var language in languages)
            if (ResolvePolicyHandler.SiteHost(policy, language, request.Tenant) is { } host) hosts[language] = host;
        return new SiteView(policy, languages, request.PrimaryHost, hosts) { PublicBaseUrl = request.PublicBaseUrl };
    }

    /// <summary>The profile in the language, else in its primary language (<c>ar</c> for <c>ar-eg</c>).</summary>
    public PublicationProfile? Profile(string language) =>
        Policy.Profiles.FirstOrDefault(p => string.Equals(p.Key, language, StringComparison.OrdinalIgnoreCase)).Value
        ?? Policy.Profiles.FirstOrDefault(p => string.Equals(p.Key, language.Split('-')[0], StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>The publication's name in the language: the profile's, else another language's, else the host.</summary>
    public string PublicationName(string language) =>
        Text(Profile(language)?.Name)
        ?? Policy.Profiles.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => Text(p.Value.Name)).OfType<string>().FirstOrDefault()
        ?? Hosts.GetValueOrDefault(language) ?? PrimaryHost ?? "";

    /// <summary>An address in the language, on its host; null when no host is known.</summary>
    public string? Url(string language, string path) =>
        (Hosts.GetValueOrDefault(language) ?? PrimaryHost) is { } host ? Core.Site.SiteUrls.Absolute(host, path, PublicBaseUrl) : null;

    /// <summary>The language a path is in (its first segment), when it is one of the site's.</summary>
    public string? LanguageOf(string? culture) =>
        culture is null ? null : Languages.FirstOrDefault(l => string.Equals(l, culture.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string? Text(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    internal static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
}
