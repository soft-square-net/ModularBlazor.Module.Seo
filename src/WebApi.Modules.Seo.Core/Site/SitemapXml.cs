using System.Globalization;
using System.Text;
using System.Xml;

namespace soft.square.net.WebApi.Modules.Seo.Core.Site;

/// <summary>A language version of an address, for <c>hreflang</c>: its language (<c>x-default</c> for the default) and its address.</summary>
public sealed record SitemapAlternate(string Language, string Href);

/// <summary>
/// One address of a sitemap part: where it is, when what readers get there last changed, its other language versions
/// (itself included, then <c>x-default</c>) and its images (the lead image).
/// </summary>
public sealed record SitemapUrl(string Loc, DateTimeOffset? LastModified, IReadOnlyList<SitemapAlternate> Alternates, IReadOnlyList<string> Images);

/// <summary>A part of the sitemap index: its address and the newest <c>lastmod</c> in it.</summary>
public sealed record SitemapRef(string Loc, DateTimeOffset? LastModified);

/// <summary>A post of the Google News sitemap: its address, the publication's name and the post's language, when it went live, its title.</summary>
public sealed record NewsSitemapUrl(string Loc, string PublicationName, string Language, DateTimeOffset PublishedAt, string Title);

/// <summary>
/// The sitemaps' XML (site-and-crawl.md, "Sitemaps"): a part (<c>urlset</c>, sitemaps.org 0.9, with Google's image extension
/// and <c>xhtml:link</c> alternates), the index (<c>sitemapindex</c>) and the Google News sitemap. UTF-8, every address
/// absolute and escaped, dates in W3C format (UTC, to the second).
/// </summary>
public static class SitemapXml
{
    public const string SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";
    public const string ImageNs = "http://www.google.com/schemas/sitemap-image/1.1";
    public const string NewsNs = "http://www.google.com/schemas/sitemap-news/0.9";
    public const string XhtmlNs = "http://www.w3.org/1999/xhtml";

    /// <summary>The most addresses a part may have (sitemaps.org's and Google's limit).</summary>
    public const int MaxUrls = 50_000;

    /// <summary>The most posts of the Google News sitemap.</summary>
    public const int MaxNews = 1_000;

    /// <summary>The images an address may have (Google's limit).</summary>
    public const int MaxImages = 1_000;

    public static string UrlSet(IEnumerable<SitemapUrl> urls) => Write(xml =>
    {
        xml.WriteStartElement("urlset", SitemapNs);
        xml.WriteAttributeString("xmlns", SitemapNs);
        xml.WriteAttributeString("xmlns", "xhtml", null, XhtmlNs);
        xml.WriteAttributeString("xmlns", "image", null, ImageNs);
        foreach (var url in urls)
        {
            xml.WriteStartElement("url", SitemapNs);
            xml.WriteElementString("loc", SitemapNs, url.Loc);
            if (url.LastModified is { } lastmod) xml.WriteElementString("lastmod", SitemapNs, Date(lastmod));
            foreach (var alternate in url.Alternates)
            {
                xml.WriteStartElement("xhtml", "link", XhtmlNs);
                xml.WriteAttributeString("rel", "alternate");
                xml.WriteAttributeString("hreflang", alternate.Language);
                xml.WriteAttributeString("href", alternate.Href);
                xml.WriteEndElement();
            }
            foreach (var image in url.Images.Take(MaxImages))
            {
                xml.WriteStartElement("image", "image", ImageNs);
                xml.WriteElementString("image", "loc", ImageNs, image);
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    });

    public static string Index(IEnumerable<SitemapRef> parts) => Write(xml =>
    {
        xml.WriteStartElement("sitemapindex", SitemapNs);
        foreach (var part in parts)
        {
            xml.WriteStartElement("sitemap", SitemapNs);
            xml.WriteElementString("loc", SitemapNs, part.Loc);
            if (part.LastModified is { } lastmod) xml.WriteElementString("lastmod", SitemapNs, Date(lastmod));
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    });

    public static string News(IEnumerable<NewsSitemapUrl> urls) => Write(xml =>
    {
        xml.WriteStartElement("urlset", SitemapNs);
        xml.WriteAttributeString("xmlns", SitemapNs);
        xml.WriteAttributeString("xmlns", "news", null, NewsNs);
        foreach (var url in urls.Take(MaxNews))
        {
            xml.WriteStartElement("url", SitemapNs);
            xml.WriteElementString("loc", SitemapNs, url.Loc);
            xml.WriteStartElement("news", "news", NewsNs);
            xml.WriteStartElement("news", "publication", NewsNs);
            xml.WriteElementString("news", "name", NewsNs, url.PublicationName);
            xml.WriteElementString("news", "language", NewsNs, NewsLanguage(url.Language));
            xml.WriteEndElement();
            xml.WriteElementString("news", "publication_date", NewsNs, Date(url.PublishedAt));
            xml.WriteElementString("news", "title", NewsNs, url.Title);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    });

    /// <summary>
    /// A language as Google News writes it: the ISO 639 code (<c>ar</c> for <c>ar-eg</c>), except Chinese, which keeps
    /// <c>zh-cn</c> or <c>zh-tw</c>.
    /// </summary>
    public static string NewsLanguage(string language)
    {
        var tag = language.Trim().ToLowerInvariant();
        if (tag is "zh-cn" or "zh-tw") return tag;
        if (tag is "zh-hans" or "zh-sg") return "zh-cn";
        if (tag is "zh-hant" or "zh-hk") return "zh-tw";
        var dash = tag.IndexOf('-');
        return dash > 0 ? tag[..dash] : tag;
    }

    /// <summary>A W3C date-time in UTC, to the second (<c>2026-12-04T09:30:00Z</c>).</summary>
    public static string Date(DateTimeOffset at) =>
        at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    internal static string Write(Action<XmlWriter> body)
    {
        var text = new Utf8StringWriter();
        using (var xml = XmlWriter.Create(text, new XmlWriterSettings { Indent = true, IndentChars = "  ", NewLineChars = "\n", Encoding = Encoding.UTF8 }))
        {
            xml.WriteStartDocument();
            body(xml);
            xml.WriteEndDocument();
        }
        return text.ToString() + "\n";
    }

    /// <summary>A string writer that declares UTF-8, the encoding the answer is sent in.</summary>
    private sealed class Utf8StringWriter() : StringWriter(CultureInfo.InvariantCulture)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}

/// <summary>Absolute addresses on the site for the crawl files.</summary>
public static class SiteUrls
{
    /// <summary>
    /// <c>https://{host}{path}</c>, the path escaped as an address must be (RFC 3986): characters outside ASCII and spaces
    /// percent-encoded as UTF-8, what is already escaped kept. A path that is already a whole http(s) address is escaped
    /// the same way and kept on its host. A host is a name without a port: when it is the host of the site's public address
    /// (<paramref name="publicBaseUrl"/>, <c>http://daily.localhost:5280</c>), that one's scheme and port are used.
    /// </summary>
    public static string Absolute(string host, string path, string? publicBaseUrl = null)
    {
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return Escape(path);
        if (path.StartsWith("//", StringComparison.Ordinal)) return "https:" + Escape(path);
        return Origin(host, publicBaseUrl) + Escape(path.StartsWith('/') ? path : "/" + path);
    }

    private static string Origin(string host, string? publicBaseUrl) =>
        Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var site) && site.Scheme is "http" or "https"
        && string.Equals(site.Host, host, StringComparison.OrdinalIgnoreCase)
            ? site.GetLeftPart(UriPartial.Authority)
            : "https://" + host;

    /// <summary>Percent-encodes what may not stand in an address as it is (non-ASCII, spaces, quotes, angle brackets).</summary>
    public static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        Span<byte> bytes = stackalloc byte[4];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c < 0x80 && c > 0x20 && c is not ('"' or '<' or '>' or '\\' or '^' or '`' or '{' or '|' or '}' or '\x7f'))
            {
                escaped.Append(c);
                continue;
            }
            var length = char.IsHighSurrogate(c) && i + 1 < text.Length
                ? Encoding.UTF8.GetBytes(text.AsSpan(i++, 2), bytes)
                : Encoding.UTF8.GetBytes(text.AsSpan(i, 1), bytes);
            for (var b = 0; b < length; b++) escaped.Append('%').Append(bytes[b].ToString("X2", CultureInfo.InvariantCulture));
        }
        return escaped.ToString();
    }
}
