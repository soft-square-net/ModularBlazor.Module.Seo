using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Suggestions;

/// <summary>
/// Wave 7b's text match: the tenant's concepts found in a post's text with the keyword linker's matching, weighted by
/// place and count, and the value each fits. English and Arabic.
/// </summary>
public class ConceptMatcherTests
{
    private static readonly IReadOnlyList<DirectoryConcept> Concepts = TestDirectory.Cairo().Concepts;

    private static PostText Text(string culture, string? headline, string? description, params string[] paragraphs) =>
        new("42", 3, culture, "post.news", null, headline, description, paragraphs, new Dictionary<string, IReadOnlyList<string>>(),
            [new ConceptValue("keywords", KeywordFits.Keywords, true), new ConceptValue("about", KeywordFits.About, true)]);

    private static ConceptMatch Of(IReadOnlyList<ConceptMatch> matches, string id) => matches.Single(m => m.Concept.Id == id);

    [Fact]
    public void English_matches_are_weighted_by_place_and_count()
    {
        var matches = ConceptMatcher.Find(Text("en", "Cairo opens metro Line 4", "A new line for Giza.",
            "The metro line opens today across Cairo.", "Cairo riders, cairo stations and CAIRO trains.", "Giza waits."), Concepts);

        var cairo = Of(matches, "102");
        (cairo.Headline, cairo.Description, cairo.FirstParagraph, cairo.Body, cairo.Text).ShouldBe((true, false, true, 4, "Cairo"));
        cairo.Score.ShouldBe(0.45 + 0.2 + 0.08 * 4, 0.0001);
        cairo.Fits.ShouldBe(KeywordFits.About); // in the headline and the first paragraph

        // "metro line" is the longer label: it takes the words wherever they are together.
        var metro = Of(matches, "101");
        (metro.Headline, metro.FirstParagraph, metro.Body).ShouldBe((true, true, 1));

        var giza = Of(matches, "103");
        (giza.Headline, giza.Description, giza.FirstParagraph, giza.Body).ShouldBe((false, true, false, 1));
        giza.Fits.ShouldBe(KeywordFits.Mentions); // a city, not the subject
        matches[0].Concept.Id.ShouldBe("102"); // strongest first
    }

    [Fact]
    public void The_longest_label_takes_the_words()
    {
        var matches = ConceptMatcher.Find(Text("en", "New Cairo gets a station", null, "Trains reach New Cairo."), Concepts);

        matches.Select(m => m.Concept.Id).ShouldBe(["104"]); // New Cairo, never Cairo inside it
        Of(matches, "104").Body.ShouldBe(1);
    }

    [Fact]
    public void Arabic_matches_with_proclitics_and_letter_forms()
    {
        var matches = ConceptMatcher.Find(Text("ar", "افتتاح الخط الرابع لمترو القاهرة", null,
            "يربط الخط الجديد الجيزة بالقاهرة.", "وبالقاهرة محطات جديدة، وللقاهرة خط آخر.", "القاهرة الجديدة تنتظر."), Concepts);

        var cairo = Of(matches, "102");
        (cairo.Headline, cairo.FirstParagraph, cairo.Body).ShouldBe((true, true, 3)); // بالقاهرة، وبالقاهرة، وللقاهرة
        cairo.Text.ShouldBe("القاهرة");
        Of(matches, "101").Headline.ShouldBeTrue(); // لمترو: ل + مترو
        Of(matches, "103").Body.ShouldBe(1);
        Of(matches, "104").Body.ShouldBe(1); // القاهرة الجديدة: the longer label
    }

    [Fact]
    public void Suffixes_and_words_inside_words_are_not_matches()
    {
        ConceptMatcher.Find(Text("en", "Cairoscope", null, "Cairos and Metropolis."), Concepts).ShouldBeEmpty();
        ConceptMatcher.Find(Text("ar", "القاهريون", null, "مصري"), Concepts).ShouldBeEmpty();
    }

    [Fact]
    public void A_value_takes_its_fit_else_keywords()
    {
        var text = Text("en", null, null);
        text.ValueFor(KeywordFits.About)!.Key.ShouldBe("about");
        text.ValueFor(KeywordFits.Mentions)!.Key.ShouldBe("keywords"); // the kind has no mentions value
        (text with { Values = [] }).ValueFor(KeywordFits.Keywords).ShouldBeNull();
    }
}
