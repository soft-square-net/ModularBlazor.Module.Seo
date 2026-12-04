using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

namespace soft.square.net.WebApi.Modules.Seo.Core.Site;

/// <summary>The site pages Module.Seo gives head values for (site-and-crawl.md, "Site pages"). Author pages come in phase 5.</summary>
public static class SitePageKinds
{
    public const string Home = "home";
    public const string Section = "section";
    public const string Tag = "tag";

    public static IReadOnlyList<string> All { get; } = [Home, Section, Tag];
}

/// <summary>A site page's head: its <c>&lt;title&gt;</c>, <c>meta description</c> and whether it is <c>noindex</c>, and why.</summary>
/// <param name="Title">The page's title.</param>
/// <param name="Description">Its description, or null when there is none to write.</param>
/// <param name="Noindex">True: the page is written <c>noindex</c> (and left out of the sitemaps); its links are still followed.</param>
/// <param name="NoindexReason">Why: <c>environment</c> (the environment is not indexed) or <c>thin</c> (a tag with too few posts); null when indexed.</param>
public sealed record SiteHeadValues(string Title, string? Description, bool Noindex, string? NoindexReason);

/// <summary>
/// The head values of the home, section and tag pages. The title is the page's name, then <c>– page N</c> after the first
/// page (each page is its own canonical), then the publication's name in that language; the home page's title is the
/// publication's name. The description is the term's or concept's own (Site passes it, from Content's lists), the home
/// page's the profile's. A tag with fewer posts than the policy's thin-tag threshold is <c>noindex</c>, and so is every
/// page where the environment may not be indexed.
/// </summary>
public static class SiteHead
{
    public const string Environment = "environment";
    public const string Thin = "thin";

    /// <param name="kind">One of <see cref="SitePageKinds"/>.</param>
    /// <param name="profile">The publication profile in the page's language, if any.</param>
    /// <param name="siteName">The name to use when the profile has none (the host).</param>
    /// <param name="name">The section's or tag's name in the language (ignored for the home page).</param>
    /// <param name="description">The section's or tag's description in the language (ignored for the home page).</param>
    /// <param name="page">The page number (1 for the first).</param>
    /// <param name="posts">How many published posts the tag has, for thin tags (null: not known, never thin).</param>
    public static SiteHeadValues Build(string kind, string language, PublicationProfile? profile, string? siteName, string? name, string? description,
        int page, int? posts, SiteSettings site, bool indexable)
    {
        var publication = Text(profile?.Name) ?? Text(siteName);
        var pageText = page > 1 ? PageWord(language) + " " + page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        string title;
        string? text;
        if (kind == SitePageKinds.Home)
        {
            title = Join(publication ?? "", pageText, null);
            text = Text(profile?.Description);
        }
        else
        {
            title = Join(Text(name) ?? "", pageText, publication);
            text = Text(description);
        }

        var thin = kind == SitePageKinds.Tag && posts is { } count && site.ThinTagThreshold > 0 && count < site.ThinTagThreshold;
        var reason = !indexable ? Environment : thin ? Thin : null;
        return new SiteHeadValues(title, text, reason is not null, reason);
    }

    /// <summary>"page" in the language: Arabic <c>صفحة</c>, else English.</summary>
    public static string PageWord(string language) =>
        language.Split('-')[0] switch { "ar" => "صفحة", "fr" => "page", "es" => "página", "de" => "Seite", _ => "page" };

    private static string Join(string first, string? second, string? third) =>
        string.Join(" – ", new[] { first, second, third }.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
