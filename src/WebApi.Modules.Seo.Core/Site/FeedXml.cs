using System.Globalization;
using System.Xml;

namespace soft.square.net.WebApi.Modules.Seo.Core.Site;

/// <summary>A feed's lead image: its address, its type when known (<c>image/webp</c>), its size, its alternative text.</summary>
public sealed record FeedImage(string Url, string? Type, int Width, int Height, string? Alt);

/// <summary>A post of a feed: its address (also its id), title, summary, lead image, when it first went live and last changed.</summary>
public sealed record FeedItem(string Link, string Title, string? Summary, FeedImage? Image, DateTimeOffset Published, DateTimeOffset Updated);

/// <summary>
/// A feed (site-and-crawl.md, "Feeds"): the page it stands for (home, section or tag) in one language, its own address,
/// the publication that writes it, and its posts, newest first.
/// </summary>
/// <param name="Title">The feed's title: the section's or tag's name with the publication's, or the publication's.</param>
/// <param name="Link">The page's address.</param>
/// <param name="Self">The feed's own address.</param>
/// <param name="Language">The language (<c>ar</c>).</param>
/// <param name="Publisher">The publication's name in the language (the feed's author until authors come in phase 5).</param>
public sealed record Feed(string Title, string? Description, string Link, string Self, string Language, string Publisher,
    IReadOnlyList<FeedItem> Items);

/// <summary>
/// RSS 2.0 and Atom (RFC 4287) for a <see cref="Feed"/>. Each item has its summary and its full lead image: Media RSS's
/// <c>media:content</c> (which news apps and Google Discover read) in both, an <c>enclosure</c> link in Atom.
/// </summary>
public static class FeedXml
{
    public const string AtomNs = "http://www.w3.org/2005/Atom";
    public const string MediaNs = "http://search.yahoo.com/mrss/";

    public static string Rss(Feed feed) => SitemapXml.Write(xml =>
    {
        xml.WriteStartElement("rss");
        xml.WriteAttributeString("version", "2.0");
        xml.WriteAttributeString("xmlns", "atom", null, AtomNs);
        xml.WriteAttributeString("xmlns", "media", null, MediaNs);
        xml.WriteStartElement("channel");
        xml.WriteElementString("title", feed.Title);
        xml.WriteElementString("link", feed.Link);
        xml.WriteElementString("description", feed.Description ?? feed.Title);
        xml.WriteElementString("language", feed.Language);
        if (feed.Items.Count > 0) xml.WriteElementString("lastBuildDate", Rfc822(feed.Items.Max(i => i.Updated)));
        xml.WriteStartElement("atom", "link", AtomNs);
        xml.WriteAttributeString("href", feed.Self);
        xml.WriteAttributeString("rel", "self");
        xml.WriteAttributeString("type", "application/rss+xml");
        xml.WriteEndElement();
        foreach (var item in feed.Items)
        {
            xml.WriteStartElement("item");
            xml.WriteElementString("title", item.Title);
            xml.WriteElementString("link", item.Link);
            xml.WriteStartElement("guid");
            xml.WriteAttributeString("isPermaLink", "true");
            xml.WriteString(item.Link);
            xml.WriteEndElement();
            xml.WriteElementString("pubDate", Rfc822(item.Published));
            if (item.Summary is { } summary) xml.WriteElementString("description", summary);
            if (item.Image is { } image) Media(xml, image);
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
    });

    public static string Atom(Feed feed) => SitemapXml.Write(xml =>
    {
        xml.WriteStartElement("feed", AtomNs);
        xml.WriteAttributeString("xml", "lang", null, feed.Language);
        xml.WriteAttributeString("xmlns", "media", null, MediaNs);
        xml.WriteElementString("id", AtomNs, feed.Self);
        xml.WriteElementString("title", AtomNs, feed.Title);
        if (feed.Description is { } description) xml.WriteElementString("subtitle", AtomNs, description);
        var updated = feed.Items.Count > 0 ? feed.Items.Max(i => i.Updated) : DateTimeOffset.UnixEpoch;
        xml.WriteElementString("updated", AtomNs, SitemapXml.Date(updated));
        Link(xml, "alternate", feed.Link, "text/html");
        Link(xml, "self", feed.Self, "application/atom+xml");
        xml.WriteStartElement("author", AtomNs);
        xml.WriteElementString("name", AtomNs, feed.Publisher);
        xml.WriteEndElement();
        foreach (var item in feed.Items)
        {
            xml.WriteStartElement("entry", AtomNs);
            xml.WriteElementString("id", AtomNs, item.Link);
            xml.WriteElementString("title", AtomNs, item.Title);
            Link(xml, "alternate", item.Link, "text/html");
            xml.WriteElementString("published", AtomNs, SitemapXml.Date(item.Published));
            xml.WriteElementString("updated", AtomNs, SitemapXml.Date(item.Updated));
            if (item.Summary is { } summary) xml.WriteElementString("summary", AtomNs, summary);
            if (item.Image is { } image)
            {
                Link(xml, "enclosure", image.Url, image.Type);
                Media(xml, image);
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    });

    /// <summary>An RFC 822 date as RSS 2.0 writes it, in GMT (<c>Fri, 04 Dec 2026 09:30:00 GMT</c>).</summary>
    public static string Rfc822(DateTimeOffset at) => at.ToUniversalTime().ToString("r", CultureInfo.InvariantCulture);

    /// <summary>An image's type from its address's extension; null when it does not say.</summary>
    public static string? ImageType(string url)
    {
        var path = url.Split('?', '#')[0];
        var dot = path.LastIndexOf('.');
        return dot < 0 || dot < path.LastIndexOf('/') ? null : path[(dot + 1)..].ToLowerInvariant() switch
        {
            "jpg" or "jpeg" => "image/jpeg",
            "png" => "image/png",
            "webp" => "image/webp",
            "avif" => "image/avif",
            "gif" => "image/gif",
            _ => null
        };
    }

    private static void Link(XmlWriter xml, string rel, string href, string? type)
    {
        xml.WriteStartElement("link", AtomNs);
        xml.WriteAttributeString("rel", rel);
        if (type is not null) xml.WriteAttributeString("type", type);
        xml.WriteAttributeString("href", href);
        xml.WriteEndElement();
    }

    private static void Media(XmlWriter xml, FeedImage image)
    {
        xml.WriteStartElement("media", "content", MediaNs);
        xml.WriteAttributeString("url", image.Url);
        xml.WriteAttributeString("medium", "image");
        if (image.Type is { } type) xml.WriteAttributeString("type", type);
        if (image.Width > 0 && image.Height > 0)
        {
            xml.WriteAttributeString("width", image.Width.ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("height", image.Height.ToString(CultureInfo.InvariantCulture));
        }
        if (!string.IsNullOrWhiteSpace(image.Alt)) xml.WriteElementString("media", "description", MediaNs, image.Alt);
        xml.WriteEndElement();
    }
}
