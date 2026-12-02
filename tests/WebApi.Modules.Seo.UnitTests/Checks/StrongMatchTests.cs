using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using static soft.square.net.WebApi.Modules.Seo.Tests.Checks.TestPosts;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary>
/// Wave 7b's rule <c>strong-match-missing</c>: a concept of the tenant the page names in the headline, or at least
/// <c>minTimes</c> times in the body, that the post leaves out. The good post names Cairo and the metro line in its
/// headline and twenty times each in its body.
/// </summary>
public class StrongMatchTests
{
    private const string Rule = PostChecker.StrongMatchRule;

    private readonly TestSources _sources = new() { Post = Good() };
    private readonly TestDirectory _directory = TestDirectory.Cairo();
    private readonly TestSuggestionStore _store = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PostChecker Checker(PolicyDocument? policy = null, IMemoryCache? cache = null) =>
        _sources.Checker(policy, cache: cache, directory: _directory, suggestions: _store);

    private static IReadOnlyList<CheckFindingDto> Of(CheckResultDto result) => [.. result.Findings.Where(f => f.Rule == Rule)];

    [Fact]
    public async Task A_concept_the_text_names_often_that_the_post_leaves_out_is_a_warning()
    {
        var found = Of((await Checker().CheckAsync("42", null, null, Ct)).Value);

        found.Select(f => (f.Message, f.Level, f.Where.Property, f.Measure)).ShouldBe(
        [
            ("“Cairo” appears 20 times but isn't a keyword.", SeoLevel.Warning, "about", new CheckMeasureDto(20, 3, "times")),
            ("“metro Line” appears 20 times but isn't a keyword.", SeoLevel.Warning, "about", new CheckMeasureDto(20, 3, "times"))
        ]);
        found[0].Fix.ShouldBe("Add Cairo to the post's keywords, or dismiss the suggestion if it isn't what the post is about.");
        // Giza and New Cairo are only in the description: too weak to warn of.
    }

    [Fact]
    public async Task A_concept_on_the_post_or_dismissed_on_it_is_not_named()
    {
        _sources.Post = Post(GoodValues().With(("keywords", new[] { "101" })), GoodBody());
        var cache = new MemoryCache(new MemoryCacheOptions());

        Of((await Checker(cache: cache).CheckAsync("42", null, null, Ct)).Value).Select(f => f.Message).ShouldBe(["“Cairo” appears 20 times but isn't a keyword."]);

        // Dismissed after a check: the next check (same version, kept answers) shows it.
        _store.Dismissed.Add(new DismissedSuggestion(42, "102", "u-1", TestClockTime.Now));
        Of((await Checker(cache: cache).CheckAsync("42", null, null, Ct)).Value).ShouldBeEmpty();
    }

    [Fact]
    public async Task Once_in_the_headline_is_enough()
    {
        _sources.Post = Post(GoodValues().With(("headline", "Giza gets a station")), [Paragraph("p1", Words(40))]);

        Of((await Checker().CheckAsync("42", null, null, Ct)).Value).Select(f => (f.Message, f.Measure)).ShouldContain(
            ("“Giza” is in the headline but isn't a keyword.", (CheckMeasureDto?)null));
    }

    [Fact]
    public async Task Arabic_words_with_proclitics_count_and_the_message_is_in_Arabic()
    {
        _sources.Post = Good("ar");
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ar");
        try
        {
            var found = Of((await Checker().CheckAsync("42", null, "ar", Ct)).Value);

            found.Select(f => f.Message).ShouldBe(
            [
                "«القاهرة» يرد 20 مرات لكنه ليس كلمة مفتاحية.",
                "«لمترو» يرد 20 مرات لكنه ليس كلمة مفتاحية." // ل + مترو: the words as written
            ]);
            found[0].Fix.ShouldBe("أضف Cairo إلى الكلمات المفتاحية للمنشور، أو استبعد الاقتراح إن لم يكن المنشور عنه.");
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    [Fact]
    public async Task Keywords_down_finds_nothing_and_says_so()
    {
        _directory.Down = true;

        var result = (await Checker().CheckAsync("42", null, null, Ct)).Value;

        Of(result).ShouldBeEmpty();
        result.Notes.ShouldContain(n => n.Contains("strong-match-missing"));
    }

    [Fact]
    public async Task The_rule_off_does_not_read_the_concepts()
    {
        var starter = StarterPolicy.Create();
        var off = starter with { Rules = [.. starter.Rules.Select(r => r.Rule == Rule ? r with { Level = SeoLevel.Off } : r)] };

        Of((await Checker(off).CheckAsync("42", null, null, Ct)).Value).ShouldBeEmpty();
        _directory.Reads.ShouldBe(0);
    }

    [Fact]
    public async Task Without_a_concept_list_the_rule_finds_nothing()
    {
        var result = (await _sources.Checker().CheckAsync("42", null, null, Ct)).Value;

        Of(result).ShouldBeEmpty();
        result.NotChecked.ShouldNotContain(Rule); // it is measured: there is nothing to say
    }
}
