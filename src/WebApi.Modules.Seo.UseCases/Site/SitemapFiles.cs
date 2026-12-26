using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Seo.Core.Site;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Site;

/// <summary>A sitemap part: its path (<c>sitemap-posts-2026-12.xml</c>) and its addresses.</summary>
public sealed record SitemapPart(string Path, IReadOnlyList<SitemapUrl> Urls)
{
    public DateTimeOffset? LastModified => Urls.Select(u => u.LastModified).Max();
}

/// <summary>
/// The sitemap's parts (site-and-crawl.md, "Sitemaps"), from Content's public lists (<see cref="SiteCatalog"/>):
/// <list type="bullet">
/// <item><c>sitemap-pages.xml</c>: every language's home page, its section pages, its tag pages (thin tags left out)
/// and the list page of each post kind that has one and has posts in the language;</item>
/// <item><c>sitemap-tournaments.xml</c>: the list page, every published tournament's page, each match's own page and each team's page of Module.Tournament, in each
/// language (<see cref="SeoOptions.Tournaments"/>; no tournament, no part);</item>
/// <item><c>sitemap-properties.xml</c>: the search page and every listing on the market of Module.RealEstate, in each language
/// (<see cref="SeoOptions.RealEstate"/>; no listing, no part);</item>
/// <item><c>sitemap-posts-{yyyy}-{MM}.xml</c>: the posts that first went live that month (UTC), newest month first; a month
/// above <see cref="SitemapXml.MaxUrls"/> addresses goes on in <c>…-2.xml</c>, <c>…-3.xml</c> (the pages part too).</item>
/// </list>
/// Each address is a post's (or page's) address in one language on that language's host, with <c>lastmod</c>, its other
/// languages and <c>x-default</c> (the post's own language; the root for home pages) as <c>hreflang</c> alternates, and
/// the lead image. Left out: <c>noindex</c> posts, posts whose canonical address is elsewhere, addresses under a path kept
/// out of <c>robots.txt</c> or a sitemap prefix left out (<see cref="SiteSettings.LeavesOutOfSitemaps"/>), and languages
/// a post is not in (Content lists a post only in its own and its translations' languages). An alternate is only
/// written for a language version that is listed itself.
/// </summary>
public sealed partial class SitemapPlan(SiteCatalog catalog)
{
    public const string PagesPart = "sitemap-pages";
    public const string PostsPart = "sitemap-posts-";
    public const string TournamentsPart = "sitemap-tournaments";
    public const string PropertiesPart = "sitemap-properties";

    public async Task<IReadOnlyList<SitemapPart>> PartsAsync(SiteView site, CancellationToken ct)
    {
        var settings = site.Policy.EffectiveSite;
        var posts = new List<(string Language, SiteListItem Item, string Loc)>();
        foreach (var language in site.Languages)
            foreach (var item in await catalog.PostsAsync(language, ct))
                if (!item.NoIndex && !item.CanonicalElsewhere && !settings.LeavesOutOfSitemaps(item.Path) && site.Url(language, item.Path) is { } loc)
                    posts.Add((language, item, loc));

        // Every listed language version of each post, for its alternates.
        var versions = posts.GroupBy(p => p.Item.PublicId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.GroupBy(p => p.Language).ToDictionary(v => v.Key, v => v.First().Loc, StringComparer.OrdinalIgnoreCase),
                StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var urls = new List<(DateTimeOffset Month, DateTimeOffset At, SitemapUrl Url)>();
        foreach (var (language, item, loc) in posts.OrderByDescending(p => p.Item.FirstPublishedAt).ThenBy(p => p.Language, StringComparer.Ordinal))
        {
            if (!seen.Add(loc)) continue;
            var alternates = Alternates(site, item, language, versions[item.PublicId]);
            var images = item.LeadImage?.Url is { } image && site.Url(language, image) is { } imageUrl ? new[] { imageUrl } : [];
            var first = item.FirstPublishedAt.ToUniversalTime();
            urls.Add((new DateTimeOffset(first.Year, first.Month, 1, 0, 0, 0, TimeSpan.Zero), item.FirstPublishedAt,
                new SitemapUrl(loc, item.UpdatedAt, alternates, images)));
        }

        var parts = new List<SitemapPart>();
        parts.AddRange(Split(PagesPart, await PagesAsync(site, ct)));
        foreach (var month in urls.GroupBy(u => u.Month).OrderByDescending(g => g.Key))
            parts.AddRange(Split(PostsPart + month.Key.ToString("yyyy-MM", CultureInfo.InvariantCulture), [.. month.Select(u => u.Url)]));
        parts.AddRange(Split(TournamentsPart, await TournamentsAsync(site, ct)));
        parts.AddRange(Split(PropertiesPart, await PropertiesAsync(site, ct)));
        return parts;
    }

    /// <summary>
    /// The tournament pages of every language (the list page, then each tournament, newest first), each with the same page in
    /// the site's other languages and <c>x-default</c> (the first language). No <c>lastmod</c>: a tournament's page changes with
    /// every result, and Module.Tournament's public list does not say when. Nothing when no tournament is published.
    /// </summary>
    private async Task<IReadOnlyList<SitemapUrl>> TournamentsAsync(SiteView site, CancellationToken ct)
    {
        var ids = await catalog.TournamentsAsync(ct);
        if (ids.Count == 0) return [];
        var prefix = "/" + catalog.TournamentPrefix.Trim('/');
        var urls = new List<SitemapUrl>();
        var matches = (await catalog.TournamentMatchesAsync(ct)).Where(m => ids.Contains(m.Tournament))
            .Select(m => $"{prefix}/{m.Tournament.ToString(CultureInfo.InvariantCulture)}/matches/{m.Number.ToString(CultureInfo.InvariantCulture)}");
        var teams = (await catalog.TournamentTeamsAsync(ct)).Where(t => ids.Contains(t.Tournament))
            .Select(t => $"{prefix}/{t.Tournament.ToString(CultureInfo.InvariantCulture)}/teams/{t.Team.ToString(CultureInfo.InvariantCulture)}");
        // The list page, then each tournament, then each match, then each team: one address per language, all of them alternates of each other.
        foreach (var path in ids.Select(id => $"{prefix}/{id.ToString(CultureInfo.InvariantCulture)}").Prepend(prefix).Concat(matches).Concat(teams))
        {
            var versions = site.Languages.Select(l => (Language: l, Loc: Page(site, l, $"/{l}{path}"))).Where(v => v.Loc is not null).ToList();
            if (versions.Count == 0) continue;
            List<SitemapAlternate> alternates = [.. versions.Select(v => new SitemapAlternate(v.Language, v.Loc!))];
            alternates.Add(new SitemapAlternate("x-default", versions[0].Loc!));
            urls.AddRange(versions.Select(v => new SitemapUrl(v.Loc!, null, alternates, [])));
        }
        return [.. urls.DistinctBy(u => u.Loc)];
    }

    /// <summary>
    /// The listing pages of every language (the search page, then each listing on the market), each with the same page in the
    /// site's other languages and <c>x-default</c> (the first language), and the listing's last change as <c>lastmod</c>.
    /// Nothing when no listing is on the market.
    /// </summary>
    private async Task<IReadOnlyList<SitemapUrl>> PropertiesAsync(SiteView site, CancellationToken ct)
    {
        var items = await catalog.ListingsAsync(ct);
        if (items.Count == 0) return [];
        var prefix = "/" + catalog.RealEstatePrefix.Trim('/');
        var urls = new List<SitemapUrl>();
        var entries = items.Select(i => ($"{prefix}/{i.Id.ToString(CultureInfo.InvariantCulture)}", i.ModifiedAt)).Prepend((prefix, (DateTimeOffset?)null));
        foreach (var (path, modified) in entries)
        {
            var versions = site.Languages.Select(l => (Language: l, Loc: Page(site, l, $"/{l}{path}"))).Where(v => v.Loc is not null).ToList();
            if (versions.Count == 0) continue;
            List<SitemapAlternate> alternates = [.. versions.Select(v => new SitemapAlternate(v.Language, v.Loc!))];
            alternates.Add(new SitemapAlternate("x-default", versions[0].Loc!));
            urls.AddRange(versions.Select(v => new SitemapUrl(v.Loc!, modified, alternates, [])));
        }
        return [.. urls.DistinctBy(u => u.Loc)];
    }

    /// <summary>The home, section, tag and post kind pages of every language.</summary>
    private async Task<IReadOnlyList<SitemapUrl>> PagesAsync(SiteView site, CancellationToken ct)
    {
        var settings = site.Policy.EffectiveSite;
        var tagPrefix = site.Policy.EffectiveLinking.TagPrefix is { } prefix ? "/" + prefix.Trim('/') : null;
        var homes = new Dictionary<string, (string Loc, DateTimeOffset? Newest)>(StringComparer.OrdinalIgnoreCase);
        var sections = new List<(string Language, SiteSubjectPage Page, string Loc)>();
        var tags = new List<(string Language, SiteSubjectPage Page, string Loc)>();
        var kinds = new List<(string Language, SiteSubjectPage Page, string Loc)>();
        var kindPages = await catalog.KindsAsync(ct);
        foreach (var language in site.Languages)
        {
            var path = $"/{language}/";
            if (!settings.LeavesOutOfSitemaps(path) && site.Url(language, path) is { } home)
                homes[language] = (home, (await catalog.PostsAsync(language, ct)).FirstOrDefault()?.FirstPublishedAt);
            foreach (var section in await catalog.SectionsAsync(language, ct))
                if (Page(site, language, $"/{language}/{section.Slug}") is { } loc) sections.Add((language, section, loc));
            // A kind's page with no post in the language is a 404: only those with posts.
            foreach (var kind in kindPages)
                if ((await catalog.PostsAsync(language, ct)).FirstOrDefault(p => p.PostKind == kind.Key) is { } newest
                    && Page(site, language, $"/{language}/{kind.UrlPrefix}") is { } loc)
                    kinds.Add((language, new SiteSubjectPage(kind.Key, kind.Key, kind.UrlPrefix, null, newest.FirstPublishedAt), loc));
            if (tagPrefix is null) continue;
            foreach (var tag in await catalog.TagsAsync(language, settings.ThinTagThreshold, ct))
                if (Page(site, language, $"/{language}{tagPrefix}/{tag.Slug}") is { } loc) tags.Add((language, tag, loc));
        }

        var urls = new List<SitemapUrl>();
        var root = site.PrimaryHost is { } primary ? SiteUrls.Absolute(primary, "/", site.PublicBaseUrl) : null;
        foreach (var (language, (loc, newest)) in homes)
        {
            List<SitemapAlternate> alternates = [.. homes.Select(h => new SitemapAlternate(h.Key, h.Value.Loc))];
            if (root is not null) alternates.Add(new SitemapAlternate("x-default", root));
            urls.Add(new SitemapUrl(loc, newest, alternates, []));
        }
        urls.AddRange(Subjects(site, sections));
        urls.AddRange(Subjects(site, tags));
        urls.AddRange(Subjects(site, kinds));
        // A kind's URL prefix may also be a section's slug: one address, listed once.
        return [.. urls.DistinctBy(u => u.Loc)];
    }

    /// <summary>Section, tag or kind pages, each with the same term's, concept's or kind's page in the other languages (the first of the site's languages as <c>x-default</c>).</summary>
    private static IEnumerable<SitemapUrl> Subjects(SiteView site, List<(string Language, SiteSubjectPage Page, string Loc)> pages)
    {
        foreach (var group in pages.GroupBy(p => p.Page.Id, StringComparer.Ordinal))
        {
            var versions = group.OrderBy(p => site.Languages.ToList().IndexOf(p.Language)).ToList();
            List<SitemapAlternate> alternates = [.. versions.Select(v => new SitemapAlternate(v.Language, v.Loc))];
            alternates.Add(new SitemapAlternate("x-default", versions[0].Loc));
            foreach (var version in versions) yield return new SitemapUrl(version.Loc, version.Page.Newest, alternates, []);
        }
    }

    private static string? Page(SiteView site, string language, string path) =>
        site.Policy.EffectiveSite.LeavesOutOfSitemaps(path) ? null : site.Url(language, path);

    /// <summary>
    /// A post's language versions that are listed, in its own order (its own language first, as Content gives them), and
    /// that first one again as <c>x-default</c>.
    /// </summary>
    private static IReadOnlyList<SitemapAlternate> Alternates(SiteView site, SiteListItem item, string language, Dictionary<string, string> listed)
    {
        var alternates = new List<SitemapAlternate>();
        foreach (var address in item.Addresses ?? [])
            if ((site.LanguageOf(address.Culture) ?? site.LanguageOf(FirstSegment(address.Path))) is { } l
                && listed.TryGetValue(l, out var href) && alternates.All(a => a.Language != l))
                alternates.Add(new SitemapAlternate(l, href));
        if (alternates.All(a => a.Language != language)) alternates.Insert(0, new SitemapAlternate(language, listed[language]));
        alternates.Add(new SitemapAlternate("x-default", alternates[0].Href));
        return alternates;
    }

    private static string? FirstSegment(string path) => path.TrimStart('/').Split('/')[0] is { Length: > 0 } s ? s : null;

    /// <summary>A part, or several (<c>name.xml</c>, <c>name-2.xml</c>, …) when it has more than <see cref="SitemapXml.MaxUrls"/> addresses.</summary>
    private static IEnumerable<SitemapPart> Split(string name, IReadOnlyList<SitemapUrl> urls)
    {
        if (urls.Count == 0) yield break;
        var n = 0;
        foreach (var chunk in urls.Chunk(SitemapXml.MaxUrls))
            yield return new SitemapPart(++n == 1 ? $"{name}.xml" : $"{name}-{SiteView.Number(n)}.xml", chunk);
    }

    /// <summary>Whether a path names a part: <c>sitemap-pages.xml</c>, <c>sitemap-posts-2026-12.xml</c>, with an optional <c>-2</c>.</summary>
    public static bool IsPart(string path) => PartPattern().IsMatch(path);

    [GeneratedRegex(@"^sitemap-(?:pages|tournaments|properties|posts-\d{4}-\d{2})(?:-[2-9]|-[1-9]\d+)?\.xml$", RegexOptions.CultureInvariant)]
    private static partial Regex PartPattern();
}

/// <summary>
/// <c>/sitemap.xml</c>: the index of the parts (<see cref="SitemapPlan"/>) on the primary host, each with its newest
/// <c>lastmod</c>. Listed in <c>robots.txt</c>. Kept five minutes. 404 where the environment may not be indexed (there is
/// no sitemap to crawl, and robots.txt names none) and when no host is known.
/// </summary>
public sealed class SitemapIndexFile(SitemapPlan plan, IOptions<SeoOptions> options) : ISiteFile
{
    public const string Path = "sitemap.xml";
    public const int MaxAgeSeconds = 300;
    public const string ContentType = "application/xml; charset=utf-8";

    public string? SitemapPath => Path;

    public bool Serves(string path) => path == Path;

    public async Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct)
    {
        if (!request.Indexable || request.PrimaryHost is not { } host) return null;
        var parts = await plan.PartsAsync(SiteView.Of(request, options.Value), ct);
        var body = SitemapXml.Index(parts.Select(p => new SitemapRef(SiteUrls.Absolute(host, "/" + p.Path, request.PublicBaseUrl), p.LastModified)));
        return new SiteFile(ContentType, body, MaxAgeSeconds);
    }
}

/// <summary>A part of the sitemap (<c>sitemap-pages.xml</c>, <c>sitemap-posts-2026-12.xml</c>); 404 for a part there is not. Kept five minutes.</summary>
public sealed class SitemapPartFile(SitemapPlan plan, IOptions<SeoOptions> options) : ISiteFile
{
    public bool Serves(string path) => SitemapPlan.IsPart(path);

    public async Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct)
    {
        if (!request.Indexable || request.PrimaryHost is null) return null;
        var parts = await plan.PartsAsync(SiteView.Of(request, options.Value), ct);
        return parts.FirstOrDefault(p => p.Path == request.Path) is { } part
            ? new SiteFile(SitemapIndexFile.ContentType, SitemapXml.UrlSet(part.Urls), SitemapIndexFile.MaxAgeSeconds)
            : null;
    }
}

/// <summary>
/// <c>/sitemap-news.xml</c> (Google News): the posts that first went live in the last 48 hours, at most 1,000, newest
/// first, each with the publication's name in its language (the profile's Google News name, else its name) and its
/// language; left out as in the other parts, and the post kinds of <see cref="SiteSettings.NewsSitemapLeaveOutKinds"/>. Listed in <c>robots.txt</c>. Kept a minute; 404 where the environment may
/// not be indexed.
/// </summary>
public sealed class NewsSitemapFile(SiteCatalog catalog, IOptions<SeoOptions> options, TimeProvider clock) : ISiteFile
{
    public const string Path = "sitemap-news.xml";
    public const int MaxAgeSeconds = 60;
    public static readonly TimeSpan Window = TimeSpan.FromHours(48);

    /// <summary>The most posts read per language for the window.</summary>
    public const int ReadAtMost = 5 * SitemapXml.MaxNews;

    public string? SitemapPath => Path;

    public bool Serves(string path) => path == Path;

    public async Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct)
    {
        if (!request.Indexable || request.PrimaryHost is null) return null;
        var site = SiteView.Of(request, options.Value);
        var settings = site.Policy.EffectiveSite;
        // To the minute, so the posts read are kept for the minute the file is.
        var now = clock.GetUtcNow();
        var since = new DateTimeOffset(now.Ticks - now.Ticks % TimeSpan.TicksPerMinute, TimeSpan.Zero) - Window;
        var news = new List<NewsSitemapUrl>();
        foreach (var language in site.Languages)
        {
            var name = Text(site.Profile(language)?.GoogleNewsName) ?? site.PublicationName(language);
            // More than the file takes, since some are left out; the window ends the reading first.
            foreach (var item in await catalog.RecentAsync(language, since, ReadAtMost, ct))
                if (!item.NoIndex && !item.CanonicalElsewhere && !settings.LeavesOutOfNewsSitemap(item.PostKind)
                    && !settings.LeavesOutOfSitemaps(item.Path) && site.Url(language, item.Path) is { } loc)
                    news.Add(new NewsSitemapUrl(loc, name, language, item.FirstPublishedAt, item.Title));
        }
        var body = SitemapXml.News(news.DistinctBy(n => n.Loc).OrderByDescending(n => n.PublishedAt).Take(SitemapXml.MaxNews));
        return new SiteFile(SitemapIndexFile.ContentType, body, MaxAgeSeconds);
    }

    private static string? Text(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
