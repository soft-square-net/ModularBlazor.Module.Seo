using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Suggestions;

/// <summary>Merging and ranking the sources' answers (design.md, "Merging and ranking").</summary>
public class SuggestionMergerTests
{
    private static KeywordSuggestion Concept(string id, double score, string name, string fits = KeywordFits.Keywords, params string[] reasons) =>
        new(score) { ConceptId = id, Name = name, Fits = [fits], Reasons = reasons };

    private static KeywordSuggestion Named(string name, double score, string? type = null, params string[] reasons) =>
        new(score) { Name = name, Type = type, Fits = [KeywordFits.Mentions], Reasons = reasons };

    private static readonly HashSet<string> None = [];

    [Fact]
    public void The_same_concept_from_several_sources_is_one_suggestion_with_every_reason_and_a_higher_score()
    {
        var merged = SuggestionMerger.Merge(
        [
            new SourceAnswer("seo", "seo.text", [Concept("102", 0.6, "Cairo", KeywordFits.About, "In the headline")]),
            new SourceAnswer("seo", "seo.together", [Concept("102", 0.5, "Cairo", KeywordFits.Mentions, "Used with Metro in 4 posts"),
                Concept("103", 0.3, "Giza")]),
            new SourceAnswer("ai", "ai", null, "Module.Ai is not installed")
        ], None, None, fits => fits == KeywordFits.About ? "about" : "keywords");

        merged.Select(s => (s.ConceptId, s.Score)).ShouldBe([("102", 0.8), ("103", 0.3)]);
        var cairo = merged[0];
        cairo.Reasons.ShouldBe(["In the headline", "Used with Metro in 4 posts"]); // the stronger source's first
        cairo.Fits.ShouldBe([KeywordFits.About, KeywordFits.Mentions]);
        cairo.Value.ShouldBe("about");
        cairo.Sources.ShouldBe(["seo.text", "seo.together"]);
        cairo.IsNew.ShouldBeFalse();
        cairo.Key.ShouldBe("102");
    }

    [Fact]
    public void Concepts_on_the_post_and_dismissed_ones_are_left_out()
    {
        var answers = new[] { new SourceAnswer("seo", "seo.text", [Concept("101", 0.9, "Metro"), Concept("102", 0.8, "Cairo"), Concept("103", 0.4, "Giza")]) };

        SuggestionMerger.Merge(answers, new HashSet<string> { "101" }, new HashSet<string> { "103" }).Select(s => s.ConceptId).ShouldBe(["102"]);
    }

    [Fact]
    public void New_names_are_one_however_written_and_join_a_concept_of_the_same_name()
    {
        var merged = SuggestionMerger.Merge(
        [
            new SourceAnswer("ai", "ai", [Named("New  Capital", 0.7, "Place", "The post's main subject"), Named("new capital", 0.5),
                Named("Cairo", 0.4, null, "Named by the AI"), Named("العاصمة الإدارية", 0.6, "Place")]),
            new SourceAnswer("seo", "seo.text", [Concept("102", 0.5, "Cairo")])
        ], None, None);

        var capital = merged.Single(s => s.Name == "New  Capital");
        (capital.IsNew, capital.Score, capital.Type, capital.Key).ShouldBe((true, 0.85, "Place", "name:new capital"));
        var cairo = merged.Single(s => s.Name == "Cairo");
        (cairo.ConceptId, cairo.Score).ShouldBe(("102", 0.7)); // the AI's name is the concept text match found
        cairo.Reasons.ShouldBe(["Named by the AI"]);
        merged.Single(s => s.Name == "العاصمة الإدارية").Key.ShouldBe("name:العاصمة الإدارية");

        SuggestionMerger.Merge([new SourceAnswer("ai", "ai", [Named("New Capital", 0.7)])], None, new HashSet<string> { "name:new capital" })
            .ShouldBeEmpty();
    }

    [Fact]
    public void At_most_a_dozen_best_first_and_invalid_ones_dropped()
    {
        var many = Enumerable.Range(1, 20).Select(i => Concept($"{i}", i / 20.0, $"c{i}")).Append(new KeywordSuggestion(2) { ConceptId = "x" });

        var merged = SuggestionMerger.Merge([new SourceAnswer("seo", "seo.text", [.. many])], None, None);

        merged.Count.ShouldBe(SuggestionMerger.MaxShown);
        merged[0].ConceptId.ShouldBe("20");
        merged.ShouldNotContain(s => s.ConceptId == "x");
    }

    [Fact]
    public void Scores_combine_and_stay_within_one() =>
        (SuggestionMerger.Combine([0.5, 0.5]), SuggestionMerger.Combine([1, 0.4]), SuggestionMerger.Combine([0.3])).ShouldBe((0.75, 1.0, 0.3));
}
