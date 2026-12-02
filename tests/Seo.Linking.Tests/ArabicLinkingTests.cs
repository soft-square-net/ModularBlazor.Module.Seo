using AngleSharp.Html.Parser;
using soft.square.net.Seo.Linking;

namespace soft.square.net.Seo.Linking.Tests;

/// <summary>Arabic bodies: proclitics joined to the word, the article, spelling variants, tashkeel, and the skip zones.</summary>
public class ArabicLinkingTests
{
    private static readonly KeywordLinkSettings Settings = new(true, 10, "nofollow", "/وسم");

    private static KeywordLinkConcept Concept(string id, string label, params string[] alternatives) =>
        new(id, label, alternatives, id, [$"https://www.wikidata.org/wiki/{id}"]);

    private static KeywordLinkResult Link(string html, params KeywordLinkConcept[] concepts) =>
        KeywordLinker.Link(html, new KeywordLinkRequest("ar", concepts, Settings));

    private static string Linked(string html, params KeywordLinkConcept[] concepts) =>
        Link(html, concepts).Links.SingleOrDefault()?.Text ?? "";

    private static readonly KeywordLinkConcept Cairo = Concept("q85", "القاهرة");
    private static readonly KeywordLinkConcept Egypt = Concept("q79", "مصر");

    [Fact]
    public void Links_a_whole_word_to_the_tag_page()
    {
        Link("<p>وصل الوفد إلى القاهرة أمس.</p>", Cairo).Html
            .ShouldBe("<p>وصل الوفد إلى <a href=\"/وسم/q85\" class=\"keyword-link\" data-concept-id=\"q85\">القاهرة</a> أمس.</p>");
    }

    [Theory]
    [InlineData("<p>زار والقاهرة مدينة.</p>", "والقاهرة")]
    [InlineData("<p>فالقاهرة مدينة.</p>", "فالقاهرة")]
    [InlineData("<p>عاش بالقاهرة طويلا.</p>", "بالقاهرة")]
    [InlineData("<p>مدينة كالقاهرة.</p>", "كالقاهرة")]
    [InlineData("<p>وبالقاهرة أيضا.</p>", "وبالقاهرة")]
    public void A_label_with_the_article_matches_after_a_proclitic(string html, string word)
    {
        Linked(html, Cairo).ShouldBe(word);
    }

    [Theory]
    [InlineData("<p>سافر للقاهرة.</p>", "للقاهرة")]
    [InlineData("<p>وللقاهرة تاريخ.</p>", "وللقاهرة")]
    [InlineData("<p>فللقاهرة سحر.</p>", "فللقاهرة")]
    public void Lam_takes_the_articles_alef(string html, string word)
    {
        Linked(html, Cairo).ShouldBe(word);
    }

    [Theory]
    [InlineData("<p>ومصر بلد.</p>", "ومصر")]
    [InlineData("<p>فمصر بلد.</p>", "فمصر")]
    [InlineData("<p>عاش بمصر.</p>", "بمصر")]
    [InlineData("<p>بلد كمصر.</p>", "كمصر")]
    [InlineData("<p>تحيا لمصر.</p>", "لمصر")]
    [InlineData("<p>وبمصر أيضا.</p>", "وبمصر")]
    [InlineData("<p>ولمصر أيضا.</p>", "ولمصر")]
    public void A_label_without_the_article_matches_after_a_proclitic(string html, string word)
    {
        Linked(html, Egypt).ShouldBe(word);
    }

    [Theory]
    [InlineData("<p>تحدث عن الاقتصاد.</p>", "الاقتصاد")]
    [InlineData("<p>يتعلق بالاقتصاد.</p>", "بالاقتصاد")]
    [InlineData("<p>دعم للاقتصاد.</p>", "للاقتصاد")]
    [InlineData("<p>والاقتصاد قوي.</p>", "والاقتصاد")]
    public void A_common_noun_matches_with_the_article(string html, string word)
    {
        Linked(html, Concept("econ", "اقتصاد")).ShouldBe(word);
    }

    [Theory]
    [InlineData("<p>المطبخ المصري.</p>")] // a suffix: Egyptian, not Egypt
    [InlineData("<p>مصريون كثيرون.</p>")]
    [InlineData("<p>زار مصرف القاهرة.</p>")] // a longer word that starts like it
    [InlineData("<p>تمصر الأمر.</p>")] // ت is not a proclitic
    public void Suffixes_and_other_words_do_not_match(string html)
    {
        Link(html, Egypt).Links.ShouldBeEmpty();
    }

    [Fact]
    public void A_short_label_takes_no_proclitic()
    {
        var free = Concept("free", "حر");
        Link("<p>البحر واسع.</p><p>بحر هائج.</p>", free).Links.ShouldBeEmpty();
        Linked("<p>هو حر الآن.</p>", free).ShouldBe("حر");
    }

    [Theory]
    [InlineData("<p>زار القاهره.</p>", "القاهره")] // ة written as ه
    [InlineData("<p>زار القَاهِرَةُ.</p>", "القَاهِرَةُ")] // tashkeel, the last vowel included
    [InlineData("<p>زار القـــاهرة.</p>", "القـــاهرة")] // tatweel
    public void Spelling_variants_and_tashkeel_match(string html, string word)
    {
        Linked(html, Cairo).ShouldBe(word);
    }

    [Theory]
    [InlineData("<p>قال احمد.</p>", "أحمد", "احمد")]
    [InlineData("<p>قال أحمد.</p>", "احمد", "أحمد")]
    [InlineData("<p>من إسرائيل.</p>", "اسرائيل", "إسرائيل")]
    [InlineData("<p>في مستشفى المدينة.</p>", "مستشفي", "مستشفى")]
    public void Alef_and_ya_forms_are_one(string html, string label, string word)
    {
        Linked(html, Concept("x", label)).ShouldBe(word);
    }

    [Fact]
    public void The_longest_label_wins()
    {
        var html = Link("<p>رئيس جمهورية مصر العربية في مصر.</p>", Egypt, Concept("are", "جمهورية مصر العربية")).Html;
        html.ShouldBe("<p>رئيس <a href=\"/وسم/are\" class=\"keyword-link\" data-concept-id=\"are\">جمهورية مصر العربية</a> في "
            + "<a href=\"/وسم/q79\" class=\"keyword-link\" data-concept-id=\"q79\">مصر</a>.</p>");
    }

    [Fact]
    public void An_alternative_label_matches()
    {
        Linked("<p>قال الرئيس السيسي.</p>", Concept("sisi", "عبد الفتاح السيسي", "السيسي")).ShouldBe("السيسي");
    }

    [Fact]
    public void Links_only_the_first_occurrence()
    {
        var result = Link("<p>القاهرة كبيرة، والقاهرة قديمة.</p><p>بالقاهرة</p>", Cairo);
        result.Links.Single().Text.ShouldBe("القاهرة");
        result.Html.Split("keyword-link").Length.ShouldBe(2);
    }

    [Theory]
    [InlineData("<h2>القاهرة</h2>")]
    [InlineData("<blockquote>في القاهرة</blockquote>")]
    [InlineData("<p><q>القاهرة</q></p>")]
    [InlineData("<figure><figcaption>القاهرة ليلا</figcaption></figure>")]
    [InlineData("<p><a href=\"/x\">أخبار القاهرة</a></p>")]
    [InlineData("<pre>القاهرة</pre>")]
    public void Never_links_inside_a_skip_zone(string zone)
    {
        var html = zone + "<p>وفي القاهرة.</p>";
        var result = Link(html, Cairo);
        result.Links.Single().Text.ShouldBe("القاهرة");
        result.Html.ShouldStartWith(zone);
    }

    [Fact]
    public void Exceptions_are_skipped()
    {
        var request = new KeywordLinkRequest("ar", [Cairo, Egypt], Settings, Exceptions: ["q85"]);
        KeywordLinker.Link("<p>القاهرة عاصمة مصر.</p>", request).Links.Select(l => l.ConceptId).ShouldBe(["q79"]);
    }

    [Fact]
    public void The_limit_counts_the_posts_own_links()
    {
        var request = new KeywordLinkRequest("ar", [Cairo, Egypt], Settings with { MaxLinks = 2 });
        KeywordLinker.Link("<p><a href=\"/a\">خبر</a> القاهرة عاصمة مصر.</p>", request).Links.Select(l => l.ConceptId).ShouldBe(["q85"]);
    }

    [Fact]
    public void Text_written_as_character_references_matches()
    {
        // A renderer that encodes every non-ASCII character (HtmlEncoder.Default) writes Arabic as references.
        const string encoded = "<p>&#x641;&#x64A; &#x627;&#x644;&#x642;&#x627;&#x647;&#x631;&#x629;.</p>";
        var result = Link(encoded, Cairo);
        result.Links.Single().Text.ShouldBe("القاهرة");
        result.Html.ShouldBe("<p>&#x641;&#x64A; <a href=\"/وسم/q85\" class=\"keyword-link\" data-concept-id=\"q85\">&#x627;&#x644;&#x642;&#x627;&#x647;&#x631;&#x629;</a>.</p>");
    }

    [Fact]
    public void A_word_split_by_markup_is_not_linked()
    {
        // و<em>الجيزة</em> is one word, والجيزة, cut by the markup: a link can not wrap it whole.
        Link("<p>زار مصر و<em>الجيزة</em>.</p>", Concept("giza", "الجيزة")).Links.ShouldBeEmpty();
    }

    [Fact]
    public void Latin_labels_in_an_Arabic_post_match()
    {
        Linked("<p>أعلنت NASA اليوم.</p>", Concept("nasa", "NASA")).ShouldBe("NASA");
        Linked("<p>أعلنت ناسا اليوم.</p>", Concept("nasa", "ناسا", "NASA")).ShouldBe("ناسا");
    }

    [Fact]
    public void A_mixed_body_parses_with_every_link_in_place()
    {
        const string html = "<article><h1>مصر والقاهرة</h1><p>عاش <strong>بالقاهرة</strong> وزار مصر ثم <em>الجيزة</em>.</p>"
            + "<blockquote><p>الأقصر</p></blockquote><p>ثم الأقصر وأسوان.</p></article>";
        var concepts = new[] { Cairo, Egypt, Concept("giza", "الجيزة"), Concept("luxor", "الأقصر"), Concept("aswan", "أسوان") };
        var result = Link(html, concepts);

        var document = new HtmlParser().ParseDocument("<body>" + result.Html + "</body>");
        var links = document.QuerySelectorAll("a.keyword-link");
        links.Select(a => a.TextContent).ShouldBe(["بالقاهرة", "مصر", "الجيزة", "الأقصر", "وأسوان"]);
        links.ShouldAllBe(a => a.ParentElement!.Closest("h1, blockquote") == null);
        KeywordLinkerTests.Strip(result.Html).ShouldBe(html);
    }
}
