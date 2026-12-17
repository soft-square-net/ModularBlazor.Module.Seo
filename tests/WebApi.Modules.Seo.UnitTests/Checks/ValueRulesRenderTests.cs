using System.Text.Json;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using static soft.square.net.WebApi.Modules.Seo.Tests.Checks.TestPosts;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary>
/// A check renders the page as readers get it, so a field's value rules (DynamicFields' docs/field-rules.md) apply to the
/// text it reads: a value its "show when" rule hides is not on the page, and a calculated value is the computed one,
/// whatever was stored for it.
/// </summary>
public class ValueRulesRenderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A match result block: the score is shown once the match has finished, the goals are counted.</summary>
    private static RenderField MatchResult() => new("block.match", 1, "Match result", "WebPageElement",
    [
        new RenderProperty("home", "Home goals", PropertyKind.Integer),
        new RenderProperty("away", "Away goals", PropertyKind.Integer),
        new RenderProperty("finished", "Finished", PropertyKind.Boolean),
        new RenderProperty("score", "Final score", PropertyKind.RichText, SchemaProperty: "text")
        {
            Rules = new ValueRules(VisibleWhen: new ValueCondition([new ValueTest("finished", TestOperator.Is, ["true"])]))
        },
        new RenderProperty("goals", "Goals", PropertyKind.Text, SchemaProperty: "text")
        {
            Rules = new ValueRules(Formula: "concat(\"Goals in the match: \", home + away)")
        }
    ]);

    private static async Task<string> PageTextAsync(bool finished)
    {
        var catalog = Catalog();
        var match = MatchResult();
        catalog.Add(match);
        var news = catalog.Field("post.news", 1)!;
        catalog.Add(news with { Children = [.. news.Children ?? [], new RenderChildRule("block.match", 1)] });

        var block = new SourceNode("m1", "block.match", 1,
            J(new { home = 3, away = 2, finished, score = "<p>Ahly three, Zamalek two</p>", goals = "Typed by hand" }), default, null);
        var sources = new TestSources { Catalog = catalog, Post = Post(GoodValues(), [Paragraph("p1", "The derby was played on Sunday."), block]) };

        var read = await sources.Checker().ReadTextAsync("42", null, Ct);

        read.IsSuccess.ShouldBeTrue(string.Join("; ", read.Errors));
        return string.Join('\n', read.Value.Paragraphs);
    }

    [Fact]
    public async Task A_value_its_show_when_rule_hides_is_not_on_the_checked_page()
    {
        var text = await PageTextAsync(finished: false);

        text.ShouldContain("The derby was played on Sunday.");
        text.ShouldNotContain("Ahly three, Zamalek two");
    }

    [Fact]
    public async Task The_value_is_on_the_checked_page_when_its_rule_holds()
    {
        (await PageTextAsync(finished: true)).ShouldContain("Ahly three, Zamalek two");
    }

    [Fact]
    public async Task A_calculated_value_is_the_computed_one_on_the_checked_page()
    {
        var text = await PageTextAsync(finished: true);

        text.ShouldContain("Goals in the match: 5");
        text.ShouldNotContain("Typed by hand");
    }
}
