using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary><c>rich-result-complete</c> from DynamicFields' answer: required gaps warn; nothing else does.</summary>
public class RichResultRuleTests
{
    private const string Rule = "rich-result-complete";

    private readonly TestSources _sources = new() { Post = TestPosts.Good() };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<CheckResultDto> CheckAsync(PolicyDocument? policy = null) =>
        (await _sources.Checker(policy).CheckAsync("42", null, null, Ct)).Value;

    [Fact]
    public async Task A_missing_required_property_warns_at_its_value()
    {
        _sources.RichResult = new("Review snippet",
        [
            new("reviewRating", true, "reviewRating", "Rating"),
            new("itemReviewed", true, null, null),
            new("datePublished", false, "datePublished", "Date")
        ]);

        var result = await CheckAsync();

        var findings = result.Findings.Where(f => f.Rule == Rule).ToList();
        findings.Count.ShouldBe(2); // the recommended one is not reported
        findings[0].Level.ShouldBe(SeoLevel.Warning);
        findings[0].Message.ShouldContain("reviewRating");
        findings[0].Where.Property.ShouldBe("reviewRating");
        findings[1].Where.Property.ShouldBeNull();
        result.Passed.ShouldBeTrue();
        result.NotChecked.ShouldNotContain(Rule);
    }

    [Fact]
    public async Task A_kind_without_a_rich_result_says_nothing()
    {
        _sources.RichResult = new(null, []);

        var result = await CheckAsync();

        result.Findings.ShouldNotContain(f => f.Rule == Rule);
        result.NotChecked.ShouldNotContain(Rule);
    }

    [Fact]
    public async Task Without_an_answer_the_rule_is_listed_as_not_checked()
    {
        _sources.RichResult = null;

        var result = await CheckAsync();

        result.NotChecked.ShouldContain(Rule);
        result.Notes.ShouldContain(n => n.Contains(Rule));
    }

    [Fact]
    public async Task A_rule_set_to_off_asks_nothing()
    {
        var starter = StarterPolicy.Create();
        var policy = starter with { Rules = [.. starter.Rules.Select(r => r.Rule == Rule ? r with { Level = SeoLevel.Off } : r)] };

        await CheckAsync(policy);

        _sources.RichResultReads.ShouldBe(0);
    }
}
