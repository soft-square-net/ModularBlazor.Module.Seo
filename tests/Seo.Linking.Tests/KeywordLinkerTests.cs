using AngleSharp.Html.Parser;
using soft.square.net.Seo.Linking;

namespace soft.square.net.Seo.Linking.Tests;

public class KeywordLinkerTests
{
    private static readonly KeywordLinkSettings TagPages = new(true, 10, "nofollow", "/tag");
    private static readonly KeywordLinkSettings NoTagPages = new(true, 10, "nofollow", null);

    private static KeywordLinkConcept Concept(string id, string label, params string[] alternatives) =>
        new(id, label, alternatives, id, [$"https://www.wikidata.org/wiki/{id}"]);

    private static KeywordLinkResult Link(string html, KeywordLinkSettings settings, string culture, params KeywordLinkConcept[] concepts) =>
        KeywordLinker.Link(html, new KeywordLinkRequest(culture, concepts, settings));

    private static string En(string html, params KeywordLinkConcept[] concepts) => Link(html, TagPages, "en", concepts).Html;

    private static string Ar(string html, params KeywordLinkConcept[] concepts) => Link(html, TagPages, "ar", concepts).Html;

    private static string A(string id, string text) => $"<a href=\"/tag/{Uri.EscapeDataString(id)}\" class=\"keyword-link\" data-concept-id=\"{id}\">{text}</a>";

    // ---- Whole words ----

    [Fact]
    public void Links_a_whole_word_match_to_the_tag_page()
    {
        En("<p>Talks in Cairo ended.</p>", Concept("cairo", "Cairo"))
            .ShouldBe($"<p>Talks in {A("cairo", "Cairo")} ended.</p>");
    }

    [Fact]
    public void Ignores_case_and_keeps_the_body_spelling()
    {
        En("<p>CAIRO is big.</p>", Concept("cairo", "Cairo")).ShouldBe($"<p>{A("cairo", "CAIRO")} is big.</p>");
    }

    [Theory]
    [InlineData("<p>Cairoan food.</p>")]
    [InlineData("<p>NewCairo opened.</p>")]
    [InlineData("<p>Cairo2 is a code.</p>")]
    public void Does_not_link_part_of_a_word(string html)
    {
        En(html, Concept("cairo", "Cairo")).ShouldBe(html);
    }

    [Theory]
    [InlineData("<p>Egypt's capital.</p>", "Egypt")]
    [InlineData("<p>(Egypt) and more.</p>", "Egypt")]
    [InlineData("<p>Egypt-based firms.</p>", "Egypt")]
    [InlineData("<p>It was Egypt.</p>", "Egypt")]
    public void Punctuation_ends_a_word(string html, string word)
    {
        En(html, Concept("egypt", "Egypt")).ShouldContain(A("egypt", word));
    }

    [Fact]
    public void A_label_of_several_words_matches_across_any_white_space()
    {
        En("<p>The United\n   Nations met.</p>", Concept("un", "United Nations"))
            .ShouldBe($"<p>The {A("un", "United\n   Nations")} met.</p>");
        En("<p>The United&nbsp;Nations met.</p>", Concept("un", "United Nations"))
            .ShouldBe($"<p>The {A("un", "United&nbsp;Nations")} met.</p>");
    }

    [Fact]
    public void Matches_alternative_labels()
    {
        En("<p>The UN said.</p>", Concept("un", "United Nations", "UN")).ShouldBe($"<p>The {A("un", "UN")} said.</p>");
    }

    [Fact]
    public void Matches_text_written_with_character_references()
    {
        En("<p>Ben &amp; Jerry&#39;s ice cream.</p>", Concept("bj", "Ben & Jerry's"))
            .ShouldBe($"<p>{A("bj", "Ben &amp; Jerry&#39;s")} ice cream.</p>");
    }

    [Fact]
    public void Matches_a_curly_apostrophe_with_a_straight_one()
    {
        En("<p>Jerry’s shop.</p>", Concept("j", "Jerry's")).ShouldContain(A("j", "Jerry’s"));
    }

    // ---- Longest first, overlaps ----

    [Fact]
    public void The_longest_label_wins_where_labels_overlap()
    {
        var html = En("<p>The New York Times reported from New York.</p>", Concept("nyt", "New York Times"), Concept("ny", "New York"));
        html.ShouldBe($"<p>The {A("nyt", "New York Times")} reported from {A("ny", "New York")}.</p>");
    }

    [Fact]
    public void A_shorter_label_is_not_linked_inside_a_longer_concept_already_linked()
    {
        var html = En("<p>The New York Times and The New York Times again, then New York.</p>",
            Concept("ny", "New York"), Concept("nyt", "New York Times"));
        html.ShouldBe($"<p>The {A("nyt", "New York Times")} and The New York Times again, then {A("ny", "New York")}.</p>");
    }

    [Fact]
    public void The_longest_of_one_concepts_labels_wins()
    {
        En("<p>Abdel Fattah el-Sisi spoke.</p>", Concept("sisi", "Sisi", "Abdel Fattah el-Sisi"))
            .ShouldBe($"<p>{A("sisi", "Abdel Fattah el-Sisi")} spoke.</p>");
    }

    [Fact]
    public void The_leftmost_match_wins_over_a_longer_one_starting_later()
    {
        var html = En("<p>New York Times</p>", Concept("ny", "New York"), Concept("yt", "York Times"));
        html.ShouldBe($"<p>{A("ny", "New York")} Times</p>");
    }

    [Fact]
    public void Two_concepts_with_the_same_label_link_the_first_one()
    {
        En("<p>Paris spoke.</p>", Concept("paris-city", "Paris"), Concept("paris-hilton", "Paris"))
            .ShouldBe($"<p>{A("paris-city", "Paris")} spoke.</p>");
    }

    // ---- First occurrence, limits ----

    [Fact]
    public void Links_only_the_first_occurrence_of_each_concept()
    {
        var result = Link("<p>Cairo, Cairo.</p><p>Cairo again, and Giza.</p>", TagPages, "en", Concept("cairo", "Cairo"), Concept("giza", "Giza"));
        result.Html.ShouldBe($"<p>{A("cairo", "Cairo")}, Cairo.</p><p>Cairo again, and {A("giza", "Giza")}.</p>");
        result.Links.Select(l => l.ConceptId).ShouldBe(["cairo", "giza"]);
    }

    [Fact]
    public void Two_labels_of_one_concept_link_once()
    {
        En("<p>The UN, or United Nations.</p>", Concept("un", "United Nations", "UN")).ShouldBe($"<p>The {A("un", "UN")}, or United Nations.</p>");
    }

    [Fact]
    public void Stops_at_the_policys_links_per_post()
    {
        var settings = TagPages with { MaxLinks = 2 };
        var result = Link("<p>Cairo, Giza and Luxor.</p>", settings, "en", Concept("cairo", "Cairo"), Concept("giza", "Giza"), Concept("luxor", "Luxor"));
        result.Links.Count.ShouldBe(2);
        result.Html.ShouldBe($"<p>{A("cairo", "Cairo")}, {A("giza", "Giza")} and Luxor.</p>");
    }

    [Fact]
    public void The_posts_own_links_count_first()
    {
        var settings = TagPages with { MaxLinks = 2 };
        var result = Link("<p><a href=\"/x\">a story</a> about Cairo, Giza and Luxor.</p>", settings, "en",
            Concept("cairo", "Cairo"), Concept("giza", "Giza"));
        result.Links.Select(l => l.ConceptId).ShouldBe(["cairo"]);
    }

    [Fact]
    public void No_links_when_the_posts_own_links_fill_the_limit()
    {
        var settings = TagPages with { MaxLinks = 1 };
        const string html = "<p><a href=\"/x\">one</a> Cairo.</p>";
        Link(html, settings, "en", Concept("cairo", "Cairo")).Html.ShouldBe(html);
    }

    [Fact]
    public void Zero_links_per_post_links_nothing()
    {
        const string html = "<p>Cairo.</p>";
        Link(html, TagPages with { MaxLinks = 0 }, "en", Concept("cairo", "Cairo")).Html.ShouldBe(html);
    }

    [Fact]
    public void An_anchor_without_href_is_not_a_link_of_the_post()
    {
        KeywordLinker.CountOwnLinks("<p><a name=\"top\"></a><a href=\"/a\">a</a><a href=\"/t\" class=\"keyword-link\">t</a></p>").ShouldBe(1);
    }

    // ---- Skip zones ----

    [Theory]
    [InlineData("h1")]
    [InlineData("h2")]
    [InlineData("h3")]
    [InlineData("h6")]
    [InlineData("blockquote")]
    [InlineData("q")]
    [InlineData("cite")]
    [InlineData("figcaption")]
    [InlineData("code")]
    [InlineData("pre")]
    public void Never_links_inside_a_skip_zone(string element)
    {
        var html = $"<{element}>Cairo</{element}><p>Cairo</p>";
        En(html, Concept("cairo", "Cairo")).ShouldBe($"<{element}>Cairo</{element}><p>{A("cairo", "Cairo")}</p>");
    }

    [Fact]
    public void Never_links_inside_a_link()
    {
        En("<p><a href=\"/about\">About Cairo</a> and Cairo.</p>", Concept("cairo", "Cairo"))
            .ShouldBe($"<p><a href=\"/about\">About Cairo</a> and {A("cairo", "Cairo")}.</p>");
    }

    [Fact]
    public void Never_links_deep_inside_a_skip_zone()
    {
        const string html = "<blockquote><p>He said <strong>Cairo <em>is</em> home</strong>.</p></blockquote>";
        En(html, Concept("cairo", "Cairo")).ShouldBe(html);
    }

    [Fact]
    public void Never_links_inside_a_table_caption()
    {
        const string html = "<table><caption>Cairo in numbers</caption><tr><td>Cairo</td></tr></table>";
        En(html, Concept("cairo", "Cairo")).ShouldBe($"<table><caption>Cairo in numbers</caption><tr><td>{A("cairo", "Cairo")}</td></tr></table>");
    }

    [Fact]
    public void Never_links_inside_an_element_marked_off()
    {
        const string html = "<div data-keyword-links=\"off\"><p>Cairo</p></div><p>Cairo</p>";
        En(html, Concept("cairo", "Cairo")).ShouldBe($"<div data-keyword-links=\"off\"><p>Cairo</p></div><p>{A("cairo", "Cairo")}</p>");
    }

    [Fact]
    public void Links_again_after_a_skip_zone_closes()
    {
        En("<figure><img src=\"a.jpg\" alt=\"Cairo\"><figcaption>Cairo at night</figcaption></figure><p>Cairo</p>", Concept("cairo", "Cairo"))
            .ShouldBe($"<figure><img src=\"a.jpg\" alt=\"Cairo\"><figcaption>Cairo at night</figcaption></figure><p>{A("cairo", "Cairo")}</p>");
    }

    [Fact]
    public void Attributes_comments_scripts_and_styles_are_never_linked()
    {
        const string html = "<p title=\"Cairo\"><!-- Cairo --></p><script>var s = 'Cairo';</script><style>.Cairo{}</style>";
        En(html, Concept("cairo", "Cairo")).ShouldBe(html);
    }

    [Fact]
    public void A_heading_first_does_not_use_up_the_concept()
    {
        var result = Link("<h2>Cairo</h2><p>In Cairo.</p>", TagPages, "en", Concept("cairo", "Cairo"));
        result.Html.ShouldBe($"<h2>Cairo</h2><p>In {A("cairo", "Cairo")}.</p>");
    }

    // ---- Words across inline markup ----

    [Fact]
    public void A_word_continued_in_inline_markup_is_not_a_whole_word()
    {
        const string html = "<p><b>Cairo</b>an food, Cairo<i>s</i>.</p>";
        En(html, Concept("cairo", "Cairo")).ShouldBe(html);
    }

    [Fact]
    public void A_word_inside_inline_markup_is_linked_inside_it()
    {
        En("<p>In <strong>Cairo</strong>.</p>", Concept("cairo", "Cairo")).ShouldBe($"<p>In <strong>{A("cairo", "Cairo")}</strong>.</p>");
    }

    [Fact]
    public void A_block_edge_ends_a_word()
    {
        En("<p>Cairo</p><p>is</p>", Concept("cairo", "Cairo")).ShouldBe($"<p>{A("cairo", "Cairo")}</p><p>is</p>");
        En("<li>Old</li><li>Cairo</li>", Concept("cairo", "Cairo")).ShouldContain(A("cairo", "Cairo"));
        En("Cairo<br>Giza", Concept("cairo", "Cairo")).ShouldBe($"{A("cairo", "Cairo")}<br>Giza");
    }

    // ---- Targets ----

    [Fact]
    public void Without_tag_pages_links_the_first_sameAs_with_the_policys_rel()
    {
        var concept = new KeywordLinkConcept("q85", "Cairo", null, "cairo", ["not a url", "https://www.wikidata.org/wiki/Q85", "https://en.wikipedia.org/wiki/Cairo"]);
        var result = Link("<p>Cairo</p>", NoTagPages, "en", concept);
        result.Html.ShouldBe("<p><a href=\"https://www.wikidata.org/wiki/Q85\" class=\"keyword-link\" data-concept-id=\"q85\" rel=\"nofollow\">Cairo</a></p>");
        result.Links.Single().External.ShouldBeTrue();
    }

    [Fact]
    public void Without_a_rel_the_sameAs_link_has_none()
    {
        var concept = new KeywordLinkConcept("q85", "Cairo", null, null, ["https://www.wikidata.org/wiki/Q85"]);
        Link("<p>Cairo</p>", NoTagPages with { Rel = null }, "en", concept).Html
            .ShouldBe("<p><a href=\"https://www.wikidata.org/wiki/Q85\" class=\"keyword-link\" data-concept-id=\"q85\">Cairo</a></p>");
    }

    [Fact]
    public void A_tag_page_link_never_has_the_rel()
    {
        Link("<p>Cairo</p>", TagPages, "en", Concept("cairo", "Cairo")).Html.ShouldNotContain("rel=");
    }

    [Fact]
    public void A_concept_without_a_slug_falls_back_to_its_sameAs()
    {
        var concept = new KeywordLinkConcept("q85", "Cairo", null, null, ["https://www.wikidata.org/wiki/Q85"]);
        Link("<p>Cairo</p>", TagPages, "en", concept).Links.Single().Href.ShouldBe("https://www.wikidata.org/wiki/Q85");
    }

    [Fact]
    public void A_concept_with_nowhere_to_link_is_not_linked_but_keeps_its_words()
    {
        var nowhere = new KeywordLinkConcept("nyt", "New York Times", null, null, null);
        var html = Link("<p>The New York Times in New York.</p>", NoTagPages, "en", nowhere,
            new KeywordLinkConcept("ny", "New York", null, null, ["https://www.wikidata.org/wiki/Q60"])).Html;
        html.ShouldBe("<p>The New York Times in <a href=\"https://www.wikidata.org/wiki/Q60\" class=\"keyword-link\" data-concept-id=\"ny\" rel=\"nofollow\">New York</a>.</p>");
    }

    [Theory]
    [InlineData("/tag", "cairo", "/tag/cairo")]
    [InlineData("/tag/", "cairo", "/tag/cairo")]
    [InlineData("tags", "cairo", "/tags/cairo")]
    [InlineData("/", "cairo", "/cairo")]
    [InlineData("/ar/وسم", "القاهرة", "/ar/وسم/%D8%A7%D9%84%D9%82%D8%A7%D9%87%D8%B1%D8%A9")]
    [InlineData("/tag", "a b&c", "/tag/a%20b%26c")]
    public void The_tag_page_is_the_prefix_and_the_escaped_slug(string prefix, string slug, string expected)
    {
        KeywordLinkSession.TagPage(prefix, slug).ShouldBe(expected);
    }

    [Fact]
    public void Attribute_values_are_encoded()
    {
        var concept = new KeywordLinkConcept("a\"b<c", "Cairo", null, null, ["https://example.org/?a=1&b=\"2\""]);
        var html = Link("<p>Cairo</p>", NoTagPages with { Rel = "nofollow" }, "en", concept).Html;
        html.ShouldContain("data-concept-id=\"a&quot;b&lt;c\"");
        html.ShouldContain("href=\"https://example.org/?a=1&amp;b=%222%22\"");
    }

    // ---- Exceptions and off ----

    [Fact]
    public void Skips_the_posts_exceptions_and_links_the_others()
    {
        var request = new KeywordLinkRequest("en", [Concept("cairo", "Cairo"), Concept("giza", "Giza")], TagPages, Exceptions: ["CAIRO"]);
        KeywordLinker.Link("<p>Cairo and Giza.</p>", request).Html.ShouldBe($"<p>Cairo and {A("giza", "Giza")}.</p>");
    }

    [Fact]
    public void An_exception_still_keeps_its_words_from_shorter_labels()
    {
        var request = new KeywordLinkRequest("en", [Concept("nyt", "New York Times"), Concept("ny", "New York")], TagPages, Exceptions: ["nyt"]);
        KeywordLinker.Link("<p>The New York Times.</p>", request).Html.ShouldBe("<p>The New York Times.</p>");
    }

    [Fact]
    public void Does_nothing_when_the_policy_turns_keyword_links_off()
    {
        const string html = "<p>Cairo</p>";
        Link(html, TagPages with { Enabled = false }, "en", Concept("cairo", "Cairo")).Html.ShouldBeSameAs(html);
    }

    [Fact]
    public void Does_nothing_when_the_post_turns_keyword_links_off()
    {
        const string html = "<p>Cairo</p>";
        var result = KeywordLinker.Link(html, new KeywordLinkRequest("en", [Concept("cairo", "Cairo")], TagPages, PostKeywordLinks: false));
        result.Html.ShouldBeSameAs(html);
        result.Links.ShouldBeEmpty();
    }

    [Fact]
    public void Nothing_matched_returns_the_same_string()
    {
        const string html = "<p>Nothing here.</p>";
        En(html, Concept("cairo", "Cairo")).ShouldBeSameAs(html);
    }

    [Fact]
    public void No_concepts_and_empty_labels_do_nothing()
    {
        En("<p>Cairo</p>").ShouldBe("<p>Cairo</p>");
        En("<p>Cairo</p>", new KeywordLinkConcept("x", "  ", ["", "C"], "x")).ShouldBe("<p>Cairo</p>");
    }

    // ---- Running again, pieces ----

    [Fact]
    public void Running_again_adds_nothing()
    {
        var concepts = new[] { Concept("cairo", "Cairo"), Concept("giza", "Giza") };
        var once = En("<p>Cairo and Giza, Cairo and Giza.</p>", concepts);
        En(once, concepts).ShouldBe(once);
    }

    [Fact]
    public void Keyword_links_already_there_count_against_the_limit()
    {
        var settings = TagPages with { MaxLinks = 1 };
        var html = $"<p>{A("cairo", "Cairo")} and Giza.</p>";
        Link(html, settings, "en", Concept("cairo", "Cairo"), Concept("giza", "Giza")).Html.ShouldBe(html);
    }

    [Fact]
    public void A_session_carries_the_concepts_and_the_limit_across_pieces()
    {
        var request = new KeywordLinkRequest("en", [Concept("cairo", "Cairo"), Concept("giza", "Giza"), Concept("luxor", "Luxor")], TagPages with { MaxLinks = 3 });
        var session = KeywordLinker.Begin(request, ownLinks: 1);
        session.LinkHtml("<p>Cairo</p>").ShouldBe($"<p>{A("cairo", "Cairo")}</p>");
        session.LinkHtml("<p>Cairo and Giza</p>").ShouldBe($"<p>Cairo and {A("giza", "Giza")}</p>");
        session.LinksLeft.ShouldBe(0);
        session.LinkHtml("<p>Luxor</p>").ShouldBe("<p>Luxor</p>");
        session.Links.Select(l => l.ConceptId).ShouldBe(["cairo", "giza"]);
    }

    [Fact]
    public void Plain_text_is_encoded_and_linked()
    {
        var session = KeywordLinker.Begin(new KeywordLinkRequest("en", [Concept("cairo", "Cairo")], TagPages));
        session.LinkText("Tom & Jerry in Cairo <today>").ShouldBe($"Tom &amp; Jerry in {A("cairo", "Cairo")} &lt;today&gt;");
    }

    [Fact]
    public void The_result_lists_the_links_with_their_text()
    {
        var link = Link("<p>Ben &amp; Jerry</p>", TagPages, "en", Concept("bj", "Ben & Jerry")).Links.Single();
        link.ShouldBe(new KeywordLink("bj", "/tag/bj", "Ben & Jerry", false));
    }

    // ---- HTML stays valid ----

    [Fact]
    public void Everything_but_the_links_is_kept_byte_for_byte()
    {
        const string html = "<P CLASS=x>Odd <B>markup</B>, Cairo &copy; 2026<br/>\n<img src=a.jpg alt='Cairo'>  <unknown-el foo>Giza</unknown-el></P>";
        var linked = En(html, Concept("cairo", "Cairo"), Concept("giza", "Giza"));
        linked.ShouldBe($"<P CLASS=x>Odd <B>markup</B>, {A("cairo", "Cairo")} &copy; 2026<br/>\n<img src=a.jpg alt='Cairo'>  <unknown-el foo>{A("giza", "Giza")}</unknown-el></P>");
        Strip(linked).ShouldBe(html);
    }

    [Fact]
    public void Every_link_parses_as_one_anchor_around_its_words()
    {
        const string html = "<section><h2>Cairo</h2><p>Cairo, <em>Giza</em> and the <span>United Nations</span>.</p>"
            + "<ul><li>Luxor</li><li><a href=\"/x\">Aswan</a> Aswan</li></ul><blockquote>Alexandria</blockquote><p>Alexandria</p></section>";
        var concepts = new[] { Concept("cairo", "Cairo"), Concept("giza", "Giza"), Concept("un", "United Nations"), Concept("luxor", "Luxor"),
            Concept("aswan", "Aswan"), Concept("alex", "Alexandria") };
        var result = Link(html, TagPages, "en", concepts);

        var document = new HtmlParser().ParseDocument("<body>" + result.Html + "</body>");
        var links = document.QuerySelectorAll("a.keyword-link");
        links.Select(a => a.GetAttribute("data-concept-id")).ShouldBe(["cairo", "giza", "un", "luxor", "aswan", "alex"]);
        links.Select(a => a.TextContent).ShouldBe(["Cairo", "Giza", "United Nations", "Luxor", "Aswan", "Alexandria"]);
        foreach (var a in links)
        {
            a.ParentElement!.Closest("a, h1, h2, h3, h4, h5, h6, blockquote, q, figcaption, caption, code, pre").ShouldBeNull();
            a.Children.Length.ShouldBe(0);
        }
        // The same tree as before, apart from the links.
        var before = new HtmlParser().ParseDocument("<body>" + html + "</body>").Body!.TextContent;
        document.Body!.TextContent.ShouldBe(before);
        Strip(result.Html).ShouldBe(html);
    }

    [Fact]
    public void Broken_markup_is_left_as_it_is()
    {
        const string html = "<p>Cairo < Giza and 3<4 <b>unclosed Luxor";
        var linked = En(html, Concept("cairo", "Cairo"), Concept("giza", "Giza"), Concept("luxor", "Luxor"));
        Strip(linked).ShouldBe(html);
        linked.ShouldContain(A("luxor", "Luxor"));
    }

    /// <summary>The HTML without the keyword links' tags: what the linker started from.</summary>
    internal static string Strip(string html) =>
        System.Text.RegularExpressions.Regex.Replace(html, "<a href=\"[^\"]*\" class=\"keyword-link\" data-concept-id=\"[^\"]*\"( rel=\"[^\"]*\")?>(.*?)</a>", "$2");
}
