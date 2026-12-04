using soft.square.net.WebApi.Modules.Seo.Core.Site;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Site;

/// <summary>The head values of site pages, and how redirects are written.</summary>
public class SiteHeadAndRedirectTests
{
    private static readonly PublicationProfile Arabic = new(Name: "اليومية", Description: "أخبار مصر والعالم");
    private static readonly PublicationProfile English = new(Name: "The Daily", Description: "News from Egypt and the world");

    [Fact]
    public void The_home_page_is_the_publication_with_its_description()
    {
        var head = SiteHead.Build(SitePageKinds.Home, "en", English, "www.daily.com", null, null, 1, null, SiteSettings.Starter, true);

        head.ShouldBe(new SiteHeadValues("The Daily", "News from Egypt and the world", false, null));
        SiteHead.Build(SitePageKinds.Home, "en", null, "www.daily.com", null, null, 3, null, SiteSettings.Starter, true).Title
            .ShouldBe("www.daily.com – page 3");
    }

    [Fact]
    public void A_section_page_after_the_first_says_its_page_in_the_language()
    {
        SiteHead.Build(SitePageKinds.Section, "ar", Arabic, null, "رياضة", "أخبار الرياضة", 2, null, SiteSettings.Starter, true)
            .ShouldBe(new SiteHeadValues("رياضة – صفحة 2 – اليومية", "أخبار الرياضة", false, null));
        SiteHead.Build(SitePageKinds.Section, "en", English, null, "Sport", " ", 1, null, SiteSettings.Starter, true)
            .ShouldBe(new SiteHeadValues("Sport – The Daily", null, false, null));
    }

    [Theory]
    [InlineData(2, 3, true)]
    [InlineData(3, 3, false)]
    [InlineData(0, 0, false)] // threshold 0: never thin
    public void A_tag_with_fewer_posts_than_the_threshold_is_noindex(int posts, int threshold, bool thin)
    {
        var site = new SiteSettings(ThinTagThreshold: threshold);

        var head = SiteHead.Build(SitePageKinds.Tag, "en", English, null, "Metro", null, 1, posts, site, true);

        head.Noindex.ShouldBe(thin);
        head.NoindexReason.ShouldBe(thin ? SiteHead.Thin : null);
    }

    [Fact]
    public void Every_page_is_noindex_where_the_environment_is_not_indexed()
    {
        foreach (var kind in SitePageKinds.All)
            SiteHead.Build(kind, "en", English, null, "Name", null, 1, 100, SiteSettings.Starter, false)
                .ShouldSatisfyAllConditions(h => h.Noindex.ShouldBeTrue(), h => h.NoindexReason.ShouldBe(SiteHead.Environment));
    }

    [Theory]
    [InlineData("/old-section/", "/old-section")]
    [InlineData("  /%D8%A3%D8%AE%D8%A8%D8%A7%D8%B1  ", "/أخبار")]
    [InlineData("/article.php?id=5", "/article.php?id=5")]
    [InlineData("/?p=12", "/?p=12")]
    [InlineData("https://www.daily.com/old?x=1", "/old?x=1")]
    public void An_old_address_is_written_as_a_decoded_path_with_its_query(string from, string stored) =>
        RedirectPaths.From(from).ShouldBe(stored);

    [Theory]
    [InlineData("/")]
    [InlineData("old")]
    [InlineData("//elsewhere.com/x")]
    [InlineData("/old#top")]
    [InlineData("/two words")]
    public void An_address_that_is_not_a_path_or_the_root_is_refused(string from) =>
        Should.Throw<DomainException>(() => RedirectPaths.From(from));

    [Fact]
    public void A_redirect_answers_301_302_or_410()
    {
        var now = DateTimeOffset.UnixEpoch;
        var moved = new Redirect("/old/", "/ar/news/", 301, " moved ", "user-1", now);
        moved.From.ShouldBe("/old");
        moved.To.ShouldBe("/ar/news");
        moved.Note.ShouldBe("moved");

        new Redirect("/campaign", "https://shop.example.com/sale", 302, null, "u", now).To.ShouldBe("https://shop.example.com/sale");
        new Redirect("/gone", "/ignored", 410, null, "u", now).To.ShouldBeNull();
        new Redirect("/home", "/", 301, null, "u", now).To.ShouldBe("/");

        Should.Throw<DomainException>(() => new Redirect("/a", "/b", 307, null, "u", now)).Message.ShouldContain("301, 302 or 410");
        Should.Throw<DomainException>(() => new Redirect("/a", null, 301, null, "u", now)).Message.ShouldContain("needs where it goes");
        Should.Throw<DomainException>(() => new Redirect("/a", "/a/", 301, null, "u", now)).Message.ShouldContain("itself");
        Should.Throw<DomainException>(() => new Redirect("/a", "ftp://x", 301, null, "u", now));
    }
}
