using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using soft.square.net.WebApi.Modules.Seo.Core.Site;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Site;

/// <summary>
/// The crawl files' XML and text: sitemap parts, the index and the news sitemap valid against the sitemaps.org and Google
/// schemas; RSS 2.0 and Atom in their shape; llms.txt in llmstxt.org's.
/// </summary>
public class CrawlXmlTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 30, 15, TimeSpan.FromHours(2));

    /// <summary>The schemas, embedded in the test assembly; every element of another namespace is validated strictly.</summary>
    private static XmlSchemaSet Schemas(params string[] names)
    {
        var set = new XmlSchemaSet();
        foreach (var name in names)
        {
            using var stream = typeof(CrawlXmlTests).Assembly.GetManifestResourceStream($"Schemas.{name}")
                               ?? throw new InvalidOperationException($"No embedded schema {name}.");
            set.Add(null, XmlReader.Create(stream));
        }
        set.Compile();
        return set;
    }

    /// <summary>Reads the document against the schemas; every warning and error is a failure.</summary>
    private static void ShouldBeValid(string xml, params string[] schemas)
    {
        var problems = new List<string>();
        var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = Schemas(schemas) };
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (_, e) => problems.Add($"{e.Severity}: {e.Message}");
        using (var reader = XmlReader.Create(new StringReader(xml), settings))
            while (reader.Read()) { }
        problems.ShouldBeEmpty();
    }

    private static SitemapUrl Url(string loc, params SitemapAlternate[] alternates) =>
        new(loc, At, alternates, ["https://cdn.daily.com/a/lead-1600.webp"]);

    [Fact]
    public void A_part_is_valid_with_alternates_and_images()
    {
        var xml = SitemapXml.UrlSet([
            Url("https://www.daily.com/en/news/a", new("en", "https://www.daily.com/en/news/a"), new("ar", "https://ar.daily.com/ar/news/b"),
                new("x-default", "https://www.daily.com/en/news/a")),
            new SitemapUrl("https://www.daily.com/en/", null, [], [])
        ]);

        ShouldBeValid(xml, "sitemap.xsd", "sitemap-image.xsd", "xhtml-link.xsd");
        xml.ShouldStartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\"");
        xml.ShouldContain("<lastmod>2026-12-04T07:30:15Z</lastmod>");
        xml.ShouldContain("<xhtml:link rel=\"alternate\" hreflang=\"x-default\" href=\"https://www.daily.com/en/news/a\" />");
        xml.ShouldContain("<image:image>\n      <image:loc>https://cdn.daily.com/a/lead-1600.webp</image:loc>");
    }

    [Fact]
    public void The_index_is_valid()
    {
        var xml = SitemapXml.Index([new SitemapRef("https://www.daily.com/sitemap-pages.xml", At), new SitemapRef("https://www.daily.com/sitemap-posts-2026-12.xml", null)]);

        ShouldBeValid(xml, "siteindex.xsd");
        XDocument.Parse(xml).Root!.Name.ShouldBe(XName.Get("sitemapindex", SitemapXml.SitemapNs));
    }

    [Fact]
    public void The_news_sitemap_is_valid_with_the_publication_and_language()
    {
        var xml = SitemapXml.News([
            new NewsSitemapUrl("https://www.daily.com/en/news/2026/12/04/abc", "The Daily", "en-gb", At, "Metro opens & runs"),
            new NewsSitemapUrl("https://ar.daily.com/ar/news/2026/12/04/abc", "اليومية", "ar", At, "افتتاح المترو")
        ]);

        ShouldBeValid(xml, "sitemap.xsd", "sitemap-news.xsd");
        var news = XNamespace.Get(SitemapXml.NewsNs);
        var first = XDocument.Parse(xml).Descendants(news + "news").First();
        first.Element(news + "publication")!.Element(news + "name")!.Value.ShouldBe("The Daily");
        first.Element(news + "publication")!.Element(news + "language")!.Value.ShouldBe("en");
        first.Element(news + "publication_date")!.Value.ShouldBe("2026-12-04T07:30:15Z");
        first.Element(news + "title")!.Value.ShouldBe("Metro opens & runs");
    }

    [Theory]
    [InlineData("ar", "ar")]
    [InlineData("ar-EG", "ar")]
    [InlineData("zh-TW", "zh-tw")]
    [InlineData("zh-hans", "zh-cn")]
    [InlineData("fil", "fil")]
    public void News_languages_are_ISO_639_codes(string language, string written) =>
        SitemapXml.NewsLanguage(language).ShouldBe(written);

    [Fact]
    public void Arabic_addresses_are_escaped_and_full_addresses_kept()
    {
        SiteUrls.Absolute("www.daily.com", "/ar/أخبار/x y").ShouldBe("https://www.daily.com/ar/%D8%A3%D8%AE%D8%A8%D8%A7%D8%B1/x%20y");
        SiteUrls.Absolute("www.daily.com", "/en/a%20b?x=1&y=2").ShouldBe("https://www.daily.com/en/a%20b?x=1&y=2");
        SiteUrls.Absolute("www.daily.com", "https://cdn.daily.com/i.webp").ShouldBe("https://cdn.daily.com/i.webp");
        SiteUrls.Absolute("www.daily.com", "en/x").ShouldBe("https://www.daily.com/en/x");
    }

    private static Feed Feed(params FeedItem[] items) => new("Metro – The Daily", "Everything about the metro", "https://www.daily.com/en/tags/metro",
        "https://www.daily.com/en/tags/metro/feed.xml", "en", "The Daily", items);

    private static readonly FeedItem Item = new("https://www.daily.com/en/news/a", "Metro opens", "The first line opened.",
        new FeedImage("https://cdn.daily.com/a/lead.webp", "image/webp", 1600, 900, "The new station"), At, At.AddHours(3));

    [Fact]
    public void Rss_has_the_channel_and_each_item_with_its_image_and_summary()
    {
        var rss = XDocument.Parse(FeedXml.Rss(Feed(Item)));
        var media = XNamespace.Get(FeedXml.MediaNs);

        rss.Root!.Name.LocalName.ShouldBe("rss");
        rss.Root.Attribute("version")!.Value.ShouldBe("2.0");
        var channel = rss.Root.Element("channel")!;
        channel.Element("title")!.Value.ShouldBe("Metro – The Daily");
        channel.Element("link")!.Value.ShouldBe("https://www.daily.com/en/tags/metro");
        channel.Element("description")!.Value.ShouldBe("Everything about the metro");
        channel.Element("language")!.Value.ShouldBe("en");
        channel.Element("lastBuildDate")!.Value.ShouldBe("Fri, 04 Dec 2026 10:30:15 GMT");
        var self = channel.Element(XNamespace.Get(FeedXml.AtomNs) + "link")!;
        (self.Attribute("rel")!.Value, self.Attribute("href")!.Value).ShouldBe(("self", "https://www.daily.com/en/tags/metro/feed.xml"));

        var item = channel.Elements("item").ShouldHaveSingleItem();
        item.Element("title")!.Value.ShouldBe("Metro opens");
        item.Element("link")!.Value.ShouldBe("https://www.daily.com/en/news/a");
        item.Element("guid")!.Attribute("isPermaLink")!.Value.ShouldBe("true");
        item.Element("pubDate")!.Value.ShouldBe("Fri, 04 Dec 2026 07:30:15 GMT");
        item.Element("description")!.Value.ShouldBe("The first line opened.");
        var image = item.Element(media + "content")!;
        image.Attribute("url")!.Value.ShouldBe("https://cdn.daily.com/a/lead.webp");
        image.Attribute("medium")!.Value.ShouldBe("image");
        image.Attribute("type")!.Value.ShouldBe("image/webp");
        (image.Attribute("width")!.Value, image.Attribute("height")!.Value).ShouldBe(("1600", "900"));
        image.Element(media + "description")!.Value.ShouldBe("The new station");
    }

    [Fact]
    public void Atom_has_the_feed_its_author_and_each_entry()
    {
        var atom = XDocument.Parse(FeedXml.Atom(Feed(Item, Item with { Link = "https://www.daily.com/en/news/b", Image = null, Summary = null })));
        var a = XNamespace.Get(FeedXml.AtomNs);

        var feed = atom.Root!;
        feed.Name.ShouldBe(a + "feed");
        feed.Attribute(XNamespace.Xml + "lang")!.Value.ShouldBe("en");
        feed.Element(a + "id")!.Value.ShouldBe("https://www.daily.com/en/tags/metro/feed.xml");
        feed.Element(a + "title")!.Value.ShouldBe("Metro – The Daily");
        feed.Element(a + "updated")!.Value.ShouldBe("2026-12-04T10:30:15Z");
        feed.Element(a + "author")!.Element(a + "name")!.Value.ShouldBe("The Daily");
        feed.Elements(a + "link").Select(l => l.Attribute("rel")!.Value).ShouldBe(["alternate", "self"]);

        var entries = feed.Elements(a + "entry").ToList();
        entries.Count.ShouldBe(2);
        var first = entries[0];
        first.Element(a + "id")!.Value.ShouldBe("https://www.daily.com/en/news/a");
        first.Element(a + "published")!.Value.ShouldBe("2026-12-04T07:30:15Z");
        first.Element(a + "updated")!.Value.ShouldBe("2026-12-04T10:30:15Z");
        first.Element(a + "summary")!.Value.ShouldBe("The first line opened.");
        var enclosure = first.Elements(a + "link").Single(l => l.Attribute("rel")!.Value == "enclosure");
        (enclosure.Attribute("href")!.Value, enclosure.Attribute("type")!.Value).ShouldBe(("https://cdn.daily.com/a/lead.webp", "image/webp"));
        first.Element(XNamespace.Get(FeedXml.MediaNs) + "content").ShouldNotBeNull();
        entries[1].Element(a + "summary").ShouldBeNull();
        entries[1].Elements(a + "link").ShouldHaveSingleItem();
    }

    [Fact]
    public void An_empty_feed_is_still_well_formed()
    {
        XDocument.Parse(FeedXml.Rss(Feed())).Root!.Element("channel")!.Element("lastBuildDate").ShouldBeNull();
        XDocument.Parse(FeedXml.Atom(Feed())).Root!.Element(XNamespace.Get(FeedXml.AtomNs) + "updated")!.Value.ShouldBe("1970-01-01T00:00:00Z");
    }

    [Theory]
    [InlineData("https://cdn/x/lead.WEBP", "image/webp")]
    [InlineData("https://cdn/x/lead.jpg?v=2", "image/jpeg")]
    [InlineData("https://cdn/x.y/lead", null)]
    public void An_image_type_comes_from_its_extension(string url, string? type) => FeedXml.ImageType(url).ShouldBe(type);

    [Fact]
    public void Llms_txt_has_the_publication_its_sections_posts_and_feeds()
    {
        var text = LlmsTxt.Build("The Daily", "News of the day,\nevery day.", "TD",
        [
            new LlmsLanguage("en", "The Daily", "https://www.daily.com/en/", null,
                [new LlmsLink("Sports", "https://www.daily.com/en/sports", "Games [and] scores")],
                [new LlmsLink("A [guide]", "https://www.daily.com/en/x", "Why")],
                [new LlmsLink("RSS (en)", "https://www.daily.com/en/feed.xml")]),
            new LlmsLanguage("ar", "اليومية", "https://ar.daily.com/ar/", null, [], [], [])
        ], "https://www.daily.com/sitemap.xml");

        text.ShouldStartWith("# The Daily\n\n> News of the day, every day.\n\nAlso known as TD.\n\nLanguages:\n\n- [The Daily (en)](https://www.daily.com/en/)\n- [اليومية (ar)](https://ar.daily.com/ar/)\n");
        text.ShouldContain("## Sections (en)\n\n- [Sports](https://www.daily.com/en/sports): Games [and] scores\n");
        text.ShouldContain("## Important posts (en)\n\n- [A \\[guide\\]](https://www.daily.com/en/x): Why\n");
        text.ShouldNotContain("(ar)\n\n-"); // no empty Arabic sections
        text.ShouldEndWith("## Optional\n\n- [Sitemap](https://www.daily.com/sitemap.xml)\n- [RSS (en)](https://www.daily.com/en/feed.xml)\n");
    }
}
