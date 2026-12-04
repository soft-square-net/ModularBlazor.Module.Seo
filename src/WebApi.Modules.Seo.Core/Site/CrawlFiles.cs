using System.Text;
using System.Text.Json;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

namespace soft.square.net.WebApi.Modules.Seo.Core.Site;

/// <summary>
/// The site's <c>robots.txt</c> (site-and-crawl.md, "Robots and AI crawlers"), built from the policy's site settings by
/// crawler group:
/// <list type="bullet">
/// <item><c>User-agent: *</c> may read everything but the paths kept out;</item>
/// <item>every blocked crawler (its group blocked and no override allowing it, or an override blocking it) is named in one
/// group with <c>Disallow: /</c>; an allowed one needs no lines (it follows <c>*</c>);</item>
/// <item>the sitemaps (<c>Sitemap:</c>, from wave 10b), then the extra lines as they are.</item>
/// </list>
/// Where the environment may not be indexed (<c>IEnvironmentIndexing</c> off), it is <c>Disallow: /</c> for every crawler
/// and nothing else.
/// </summary>
public static class RobotsTxt
{
    public static string Build(SiteSettings site, bool indexable, IReadOnlyList<string>? sitemaps = null)
    {
        var text = new StringBuilder();
        if (!indexable)
        {
            text.Append("# This environment is not indexed.\n");
            text.Append("User-agent: *\nDisallow: /\n");
            return text.ToString();
        }

        text.Append("User-agent: *\n");
        var paths = site.Disallow ?? [];
        if (paths.Count == 0) text.Append("Allow: /\n");
        foreach (var path in paths) text.Append("Disallow: ").Append(path).Append('\n');

        var blocked = Blocked(site);
        foreach (var group in blocked.GroupBy(b => b.Group))
        {
            text.Append('\n').Append("# ").Append(GroupTitle(group.Key)).Append(": blocked\n");
            foreach (var crawler in group) text.Append("User-agent: ").Append(crawler.UserAgent).Append('\n');
            text.Append("Disallow: /\n");
        }

        if (sitemaps is { Count: > 0 })
        {
            text.Append('\n');
            foreach (var sitemap in sitemaps) text.Append("Sitemap: ").Append(sitemap).Append('\n');
        }

        if (site.RobotsLines is { Count: > 0 } lines)
        {
            text.Append('\n');
            foreach (var line in lines) text.Append(line).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>
    /// The crawlers kept out, in the shipped list's order, then the tenant's own (tokens the list does not know) by name.
    /// Their group is the shipped one; the tenant's own are in <c>other</c>.
    /// </summary>
    public static IReadOnlyList<Crawler> Blocked(SiteSettings site)
    {
        var shipped = CrawlerCatalog.All.Where(c => !site.Allows(c));
        var own = (site.Crawlers ?? new Dictionary<string, bool>())
            .Where(c => !c.Value && CrawlerCatalog.Find(c.Key) is null)
            .OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
            .Select(c => new Crawler(c.Key, OtherGroup, ""));
        return [.. shipped, .. own];
    }

    /// <summary>The group of a tenant's own crawler (a token the shipped list does not know).</summary>
    public const string OtherGroup = "other";

    private static string GroupTitle(string group) => group switch
    {
        CrawlerGroups.Search => "Search",
        CrawlerGroups.AiAnswers => "AI answers",
        CrawlerGroups.AiTraining => "AI training",
        _ => "Other crawlers"
    };
}

/// <summary>
/// <c>/.well-known/tdmrep.json</c>: the W3C TDM Reservation Protocol, the EU's machine-readable opt-out from text and
/// data mining (site-and-crawl.md). It follows the AI training choice: blocked (or the environment not indexed), every
/// path is reserved (<c>tdm-reservation: 1</c>); allowed, nothing is (<c>0</c>).
/// </summary>
public static class TdmRep
{
    public static string Build(SiteSettings site, bool indexable)
    {
        var reserved = !indexable || !site.AllowsTraining;
        return JsonSerializer.Serialize(new[] { new Dictionary<string, object> { ["location"] = "/", ["tdm-reservation"] = reserved ? 1 : 0 } });
    }
}
