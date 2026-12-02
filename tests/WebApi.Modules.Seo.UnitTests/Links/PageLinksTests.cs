using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Links;

/// <summary>Reading a rendered page's links for the link graph, and the paths links are compared by.</summary>
public class PageLinksTests
{
    private static readonly string[] Hosts = ["www.example.com"];

    [Theory]
    [InlineData("/news/line-4", "/news/line-4")]
    [InlineData("/news/line-4/?utm=x#top", "/news/line-4")]
    [InlineData("https://www.example.com/news/line-4", "/news/line-4")]
    [InlineData("https://example.com/news/line-4", "/news/line-4")]
    [InlineData("//www.example.com/tag/cairo", "/tag/cairo")]
    [InlineData("/tag/%D8%A7%D9%84%D9%82%D8%A7%D9%87%D8%B1%D8%A9", "/tag/القاهرة")]
    [InlineData("https://www.wikidata.org/wiki/Q85", null)]
    [InlineData("mailto:desk@example.com", null)]
    [InlineData("#section", null)]
    [InlineData("javascript:void(0)", null)]
    public void Paths_are_the_sites_own_addresses_without_host_query_or_trailing_slash(string href, string? path) =>
        LinkPaths.Normalize(href, Hosts).ShouldBe(path);

    [Fact]
    public void Reads_every_body_link_but_the_related_list_and_the_page_itself()
    {
        const string html = """
            <html><head><link rel="canonical" href="/news/line-4"></head><body>
              <h1>Cairo opens metro Line 4</h1>
              <p>The <a href="https://www.wikidata.org/wiki/Q85" class="keyword-link" data-concept-id="q85" rel="nofollow">Cairo</a>
                 metro and <a href="/news/line-3">  the   old line </a>, <a href="/news/line-4#map">this page</a>,
                 <a href="mailto:desk@example.com">mail</a> and <a href="https://www.example.com/tag/metro" class="keyword-link" data-concept-id="q1">Metro</a>.</p>
              <aside class="seo-related"><ul><li><a href="/news/line-2">Line 2</a></li></ul></aside>
            </body></html>
            """;

        var links = PageLinks.Read(html, Hosts, "/news/line-4");

        links.Select(l => (l.Path, l.Anchor, l.Keyword, l.ConceptId, l.Rel)).ShouldBe(
        [
            (null, "Cairo", true, "q85", "nofollow"),
            ("/news/line-3", "the old line", false, null, null),
            ("/tag/metro", "Metro", true, "q1", null)
        ]);
        PageLinks.Title(html).ShouldBe("Cairo opens metro Line 4");
    }

    [Fact]
    public void Reads_Arabic_pages()
    {
        const string html = """
            <html lang="ar" dir="rtl"><head><title>افتتاح الخط الرابع</title></head><body>
              <p>وصل الوفد <a href="/tag/%D8%A7%D9%84%D9%82%D8%A7%D9%87%D8%B1%D8%A9" class="keyword-link" data-concept-id="q85">بالقاهرة</a>
                 وقرأ <a href="/news/%D8%AE%D8%A8%D8%B1">الخبر السابق</a>.</p></body></html>
            """;

        var links = PageLinks.Read(html, Hosts);

        links.Select(l => (l.Path, l.Anchor, l.Keyword)).ShouldBe([("/tag/القاهرة", "بالقاهرة", true), ("/news/خبر", "الخبر السابق", false)]);
        PageLinks.Title(html).ShouldBe("افتتاح الخط الرابع");
    }

    [Fact]
    public void Kept_rows_are_cut_to_their_columns_and_a_target_can_be_gone()
    {
        var link = new PostLink(1, "EN", "/x", "/x", new string('a', 900), false, null, null, DateTimeOffset.UnixEpoch);
        link.Culture.ShouldBe("en");
        link.Anchor.Length.ShouldBe(PostLink.AnchorMaxLength);
        link.Internal.ShouldBeTrue();
        link.PointTo(7);
        link.TargetGone(DateTimeOffset.UnixEpoch);
        link.Status.ShouldBe(PostLink.Gone);
        link.PointTo(7);
        link.Status.ShouldBeNull();
    }

    [Fact]
    public void A_cornerstone_needs_a_post_a_source_and_who_marked_it()
    {
        Should.Throw<DomainException>(() => new Cornerstone(0, Cornerstone.FromEditor, "u", DateTimeOffset.UnixEpoch));
        Should.Throw<DomainException>(() => new Cornerstone(1, "robot", "u", DateTimeOffset.UnixEpoch));
        Should.Throw<DomainException>(() => new Cornerstone(1, Cornerstone.FromEditor, " ", DateTimeOffset.UnixEpoch));
        Should.Throw<DomainException>(() => new Cornerstone(1, Cornerstone.FromEditor, "u", DateTimeOffset.UnixEpoch, new string('n', 501)));

        var marked = new Cornerstone(1, Cornerstone.FromPost, "content", DateTimeOffset.UnixEpoch);
        marked.MarkByEditor("u-2", DateTimeOffset.UnixEpoch, " the main one ");
        (marked.Source, marked.MarkedBy, marked.Note).ShouldBe((Cornerstone.FromEditor, "u-2", "the main one"));
    }

    [Fact]
    public void An_older_event_is_not_accepted()
    {
        var post = new IndexedPost(1, "p1");
        post.Update(5, "post.news", "T", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, false, DateTimeOffset.UnixEpoch);
        post.Accepts(4).ShouldBeFalse();
        post.Accepts(5).ShouldBeTrue();
        post.Accepts(6).ShouldBeTrue();
    }
}
