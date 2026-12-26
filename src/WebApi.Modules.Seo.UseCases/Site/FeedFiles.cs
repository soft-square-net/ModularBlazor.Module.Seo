using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Seo.Core.Site;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Site;

/// <summary>
/// The feeds (site-and-crawl.md, "Feeds"), RSS 2.0 (<c>feed.xml</c>) and Atom (<c>atom.xml</c>), per language, from the
/// first page of Content's public lists (<see cref="SeoOptions.FeedItems"/> posts, newest first):
/// <list type="bullet">
/// <item>the home page: <c>/{language}/feed.xml</c>, <c>/{language}/atom.xml</c>;</item>
/// <item>a section: <c>/{language}/{term-slug}/feed.xml</c> (a Taxonomies term's slug or id);</item>
/// <item>a tag: <c>/{language}{tagPrefix}/{slug}/feed.xml</c> (<c>/ar/tags/metro/feed.xml</c>; a concept's slug or id), while the site has tag pages.</item>
/// </list>
/// Each post has its summary and its full lead image. 404 for a language that is not the site's, a section or tag there is
/// not, and when no host is known. Feeds are for readers, so they are served whatever the indexable flag (the pages they
/// link to carry the <c>noindex</c>). Kept five minutes.
/// </summary>
public sealed class FeedFile(SiteCatalog catalog, IOptions<SeoOptions> options) : ISiteFile
{
    public const string Rss = "feed.xml";
    public const string Atom = "atom.xml";
    public const int MaxAgeSeconds = 300;
    public const string RssType = "application/rss+xml; charset=utf-8";
    public const string AtomType = "application/atom+xml; charset=utf-8";

    public bool Serves(string path) =>
        path.IndexOf('/') > 0 && (path.EndsWith("/" + Rss, StringComparison.Ordinal) || path.EndsWith("/" + Atom, StringComparison.Ordinal));

    public async Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct)
    {
        var segments = request.Path.Split('/');
        if (segments.Any(s => s.Length == 0)) return null;
        var site = SiteView.Of(request, options.Value);
        if (site.LanguageOf(segments[0]) is not { } language) return null;
        var middle = segments[1..^1];
        var atom = segments[^1] == Atom;

        var tagPrefix = site.Policy.EffectiveLinking.TagPrefix?.Trim('/') is { Length: > 0 } p ? p.Split('/') : null;
        SiteListQuery query;
        string pagePath;
        if (middle.Length == 0)
        {
            query = new SiteListQuery(language);
            pagePath = $"/{language}/";
        }
        else if (tagPrefix is not null && middle.Length == tagPrefix.Length + 1 && middle[..^1].SequenceEqual(tagPrefix, StringComparer.Ordinal))
        {
            query = new SiteListQuery(language, SiteListKind.Concept, middle[^1]);
            pagePath = $"/{language}/{string.Join('/', tagPrefix)}/";
        }
        else if (middle.Length == 1)
        {
            query = new SiteListQuery(language, SiteListKind.Term, middle[0]);
            pagePath = $"/{language}/";
        }
        else return null;

        var page = await catalog.PageAsync(query with { PageSize = Math.Clamp(options.Value.FeedItems, 1, SiteCatalog.ListPageSize) }, ct);
        if (page is null) return null;
        var subject = query.Kind switch { SiteListKind.Term => page.Term, SiteListKind.Concept => page.Concept, _ => null };
        if (query.Kind != SiteListKind.All && subject is null) return null;
        if (subject is not null) pagePath += subject.Slug;

        var publisher = site.PublicationName(language);
        if (site.Url(language, pagePath) is not { } link || site.Url(language, "/" + request.Path) is not { } self) return null;
        var feed = new Feed(
            subject is null ? publisher : $"{subject.Name} – {publisher}",
            subject is null ? Text(site.Profile(language)?.Description) : Text(subject.Description),
            link, self, language, publisher,
            [.. page.Items.Select(i => Item(site, language, i)).OfType<FeedItem>()]);
        return atom
            ? new SiteFile(AtomType, FeedXml.Atom(feed), MaxAgeSeconds)
            : new SiteFile(RssType, FeedXml.Rss(feed), MaxAgeSeconds);
    }

    private static FeedItem? Item(SiteView site, string language, SiteListItem item)
    {
        if (site.Url(language, item.Path) is not { } link) return null;
        FeedImage? image = null;
        if (item.LeadImage is { Url: { } url } lead && site.Url(language, url) is { } imageUrl)
            image = new FeedImage(imageUrl, FeedXml.ImageType(imageUrl), lead.Width, lead.Height, Text(lead.Alt));
        return new FeedItem(link, item.Title, Text(item.Summary), image, item.FirstPublishedAt, item.UpdatedAt);
    }

    private static string? Text(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>
/// <c>/llms.txt</c> (site-and-crawl.md, "Robots and AI crawlers"), only while the policy turns it on
/// (<see cref="SiteSettings.LlmsTxt"/>) and the environment may be indexed: the publication profile (name, description,
/// alternate name, in the language served on the primary host), each language's home page and sections, its recent important posts (the cornerstones, newest first,
/// those the sitemaps list, at most <see cref="MaxPosts"/> per language), then the sitemap and the feeds. Kept an hour.
/// </summary>
public sealed class LlmsTxtFile(SiteCatalog catalog, ILinkGraphStore graph, IOptions<SeoOptions> options) : ISiteFile
{
    public const string Path = "llms.txt";
    public const int MaxPosts = 20;

    public bool Serves(string path) => path == Path;

    public async Task<SiteFile?> ServeAsync(SiteRequest request, CancellationToken ct)
    {
        var settings = request.Policy.Policy.EffectiveSite;
        if (!settings.LlmsTxt || !request.Indexable) return null;
        var site = SiteView.Of(request, options.Value);

        var marked = await graph.CornerstonesAsync(ct);
        var cornerstones = marked.Count == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : (await graph.PostsAsync([.. marked.Select(c => c.PostId)], ct)).Select(p => p.PublicId).ToHashSet(StringComparer.Ordinal);

        var languages = new List<LlmsLanguage>();
        foreach (var language in site.Languages)
        {
            if (site.Url(language, $"/{language}/") is not { } home) continue;
            var profile = site.Profile(language);
            var sections = (await catalog.SectionsAsync(language, ct))
                .Select(s => site.Url(language, $"/{language}/{s.Slug}") is { } url ? new LlmsLink(s.Name, url, s.Description) : null)
                .OfType<LlmsLink>().ToList();
            var posts = cornerstones.Count == 0 ? [] : (await catalog.PostsAsync(language, ct))
                .Where(i => cornerstones.Contains(i.PublicId) && !i.NoIndex && !i.CanonicalElsewhere && !settings.LeavesOutOfSitemaps(i.Path))
                .Take(MaxPosts)
                .Select(i => site.Url(language, i.Path) is { } url ? new LlmsLink(i.Title, url, i.Summary) : null)
                .OfType<LlmsLink>().ToList();
            List<LlmsLink> feeds = site.Url(language, $"/{language}/{FeedFile.Rss}") is { } feed ? [new LlmsLink($"RSS ({language})", feed)] : [];
            languages.Add(new LlmsLanguage(language, profile?.Name, home, profile?.Description, sections, posts, feeds));
        }

        // The publication is named in the language served on the primary host (else the first): the site's main edition.
        var first = site.Languages.FirstOrDefault(l => site.Hosts.GetValueOrDefault(l) == site.PrimaryHost) ?? site.Languages.FirstOrDefault() ?? "";
        var lead = site.Languages.OrderBy(l => l == first ? 0 : 1).Select(site.Profile).OfType<PublicationProfile>().ToList();
        var body = LlmsTxt.Build(site.PublicationName(first),
            lead.Select(p => p.Description).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)),
            lead.Select(p => p.AlternateName).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)),
            languages,
            site.PrimaryHost is { } host ? SiteUrls.Absolute(host, "/" + SitemapIndexFile.Path, site.PublicBaseUrl) : null);
        return new SiteFile("text/plain; charset=utf-8", body, RobotsFile.MaxAgeSeconds);
    }
}
