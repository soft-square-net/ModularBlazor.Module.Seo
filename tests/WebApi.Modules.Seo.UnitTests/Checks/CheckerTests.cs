using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Contracts.Providers;
using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using static soft.square.net.WebApi.Modules.Seo.Tests.Checks.TestPosts;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Checks;

/// <summary>The checker around the rules: the policy's levels and limits, languages, kept answers, and what fails.</summary>
public class CheckerTests
{
    private readonly TestSources _sources = new() { Post = Good() };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PolicyDocument Policy(string rule, SeoLevel? level = null, Dictionary<string, int>? limits = null, RuleOverride? over = null)
    {
        var starter = StarterPolicy.Create();
        return starter with
        {
            Rules = [.. starter.Rules.Select(r => r.Rule != rule ? r : r with
            {
                Level = level ?? r.Level,
                Limits = limits ?? r.Limits,
                Overrides = over is null ? r.Overrides : [.. r.Overrides ?? [], over]
            })]
        };
    }

    private const string LongHeadline = "Cairo opens metro Line 4 as the city's population passes twenty million people";

    // ---- The policy ----

    [Fact]
    public async Task The_policy_decides_the_level_a_rule_set_to_blocks_stops_publishing()
    {
        _sources.Post = Post(GoodValues().With(("headline", LongHeadline)), GoodBody());

        var result = (await _sources.Checker(Policy("title-width", SeoLevel.Blocks)).CheckAsync("42", 3, null, Ct)).Value;

        result.Findings[0].Rule.ShouldBe("title-width"); // blocks first
        result.Findings[0].Level.ShouldBe(SeoLevel.Blocks);
        result.Findings.Single(f => f.Rule == "x-set").Level.ShouldBe(SeoLevel.Warning); // the X card's title falls back to it
        result.Passed.ShouldBeFalse();
        result.PolicyVersion.ShouldBe(1);
    }

    [Fact]
    public async Task A_rule_set_to_off_is_not_run()
    {
        _sources.Post = Post(GoodValues().With(("description", null)), GoodBody());

        var result = (await _sources.Checker(Policy("description-required", SeoLevel.Off)).CheckAsync("42", null, null, Ct)).Value;

        result.Findings.ShouldBeEmpty();
        result.Passed.ShouldBeTrue();
        result.NotChecked.ShouldNotContain("description-required");
    }

    [Fact]
    public async Task The_policy_sets_the_limits_and_its_overrides_per_kind_and_language()
    {
        var policy = Policy("title-width", limits: new() { ["maxPixels"] = 200 },
            over: new RuleOverride(PostKind: "post.news", Language: "ar", Limits: new Dictionary<string, int> { ["maxPixels"] = 900 }));

        One(await _sources.Checker(policy).CheckAsync("42", null, null, Ct), "title-width").Measure!.Limit.ShouldBe(200);
        _sources.Post = Good("ar");
        (await _sources.Checker(policy).CheckAsync("42", null, null, Ct)).Value.Findings.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_regional_language_takes_its_languages_policy()
    {
        var policy = Policy("title-width", over: new RuleOverride(Language: "ar", Level: SeoLevel.Blocks, Limits: new Dictionary<string, int> { ["maxPixels"] = 100 }));
        _sources.Post = Post(GoodValues(), GoodBody(), translations: [Translation("ar-EG", new() { ["headline"] = "عنوان مصري طويل بما يكفي" })],
            slugs: new Dictionary<string, string> { ["en"] = "a", ["ar-EG"] = "b" });

        var finding = One(await _sources.Checker(policy).CheckAsync("42", null, "ar-EG", Ct), "title-width");

        finding.Level.ShouldBe(SeoLevel.Blocks);
        finding.Where.Culture.ShouldBe("ar-EG");
    }

    [Fact]
    public async Task A_rule_the_stored_policy_gives_no_limit_is_skipped_with_a_note_never_the_check()
    {
        var broken = new FakeRule("title-width", _ => throw new KeyNotFoundException("maxPixels"));
        var rules = BuiltInPageRules.All.Where(r => r.Key != "title-width").Append(broken);

        var result = (await _sources.Checker(rules: rules).CheckAsync("42", null, null, Ct)).Value;

        result.NotChecked.ShouldContain("title-width");
        result.Notes.ShouldContain(n => n.StartsWith("title-width could not be measured"));
        result.Passed.ShouldBeTrue();
    }

    // ---- Kept answers ----

    [Fact]
    public async Task An_answer_is_kept_for_the_same_version_and_a_new_version_is_checked_again()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var checker = _sources.Checker(cache: cache);

        var first = (await checker.CheckAsync("42", null, null, Ct)).Value;
        var reads = _sources.CatalogReads;
        var second = (await checker.CheckAsync("42", null, null, Ct)).Value;

        second.ShouldBeSameAs(first);
        _sources.CatalogReads.ShouldBe(reads);
        _sources.PostReads.ShouldBe(2); // the post is always read: only someone who may read it gets the answer

        _sources.Post = Post(GoodValues().With(("description", null)), GoodBody(), version: 4);
        var third = (await checker.CheckAsync("42", null, null, Ct)).Value;
        third.Post.Version.ShouldBe(4);
        third.Passed.ShouldBeFalse();
    }

    [Fact]
    public async Task Kept_answers_are_per_tenant()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        await _sources.Checker(cache: cache, tenant: "acme").CheckAsync("42", null, null, Ct);
        var reads = _sources.CatalogReads;

        await _sources.Checker(cache: cache, tenant: "globex").CheckAsync("42", null, null, Ct);

        _sources.CatalogReads.ShouldBeGreaterThan(reads);
    }

    [Fact]
    public async Task An_older_version_asked_for_is_noted_the_current_one_is_checked()
    {
        var result = (await _sources.Checker().CheckAsync("42", 2, null, Ct)).Value;

        result.Post.Version.ShouldBe(3);
        result.Notes.ShouldContain(n => n.Contains("Version 2 was asked"));
    }

    // ---- What fails ----

    [Fact]
    public async Task A_post_the_caller_may_not_read_is_not_found()
    {
        (await _sources.Checker().CheckAsync("7", null, null, Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task Content_or_DynamicFields_down_is_unavailable()
    {
        _sources.Status = PostReadStatus.Unavailable;
        (await _sources.Checker().CheckAsync("42", null, null, Ct)).Status.ShouldBe(ResultStatus.Unavailable);

        _sources.Status = PostReadStatus.Found;
        _sources.DynamicFieldsDown = true;
        (await _sources.Checker().CheckAsync("42", null, null, Ct)).Status.ShouldBe(ResultStatus.Unavailable);
    }

    [Fact]
    public async Task A_post_whose_field_DynamicFields_does_not_have_is_unavailable()
    {
        _sources.Post = Post(GoodValues(), GoodBody(), kind: "post.unknown");

        var result = await _sources.Checker().CheckAsync("42", null, null, Ct);

        result.Status.ShouldBe(ResultStatus.Unavailable);
        result.Errors.ShouldContain(e => e.Contains("post.unknown"));
    }

    [Fact]
    public async Task A_post_without_a_kind_or_a_language_without_a_translation_is_invalid()
    {
        (await _sources.Checker().CheckAsync("42", null, "fr", Ct)).Status.ShouldBe(ResultStatus.Invalid);

        _sources.Post = new SourcePost(42, "post.article", 1, "Old body", new SourceDocument(SourceDocument.LegacySchemaId, 1, J(new { title = "Old" }), default, null), null, null);
        (await _sources.Checker().CheckAsync("42", null, null, Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task A_post_that_names_no_language_is_checked_in_the_one_Content_says_it_is_in()
    {
        var unnamed = Post(GoodValues("ar").With(("inLanguage", null)), GoodBody("ar"), slugs: new Dictionary<string, string>());
        _sources.Post = unnamed;
        (await _sources.Checker().CheckAsync("42", null, "ar", Ct)).Status.ShouldBe(ResultStatus.Invalid); // a Content that does not say: English, as before

        _sources.Post = unnamed with { Language = "ar" };

        (await _sources.Checker().CheckAsync("42", null, "ar", Ct)).Value.Post.Culture.ShouldBe("ar");
        (await _sources.Checker().CheckAsync("42", null, null, Ct)).Value.Post.Culture.ShouldBe("ar");
        (await _sources.Checker().CheckAsync("42", null, "en", Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("42", "a b")]
    [InlineData("42", "ar_EG")]
    public async Task A_bad_request_is_invalid(string postId, string? culture)
    {
        (await _sources.Checker().CheckAsync(postId, null, culture, Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    // ---- Several languages ----

    [Fact]
    public async Task Every_language_of_the_post_is_checked_when_none_is_named()
    {
        _sources.Post = Post(GoodValues(), GoodBody(), translations: [Translation("ar", new() { ["headline"] = "عنوان" })],
            slugs: new Dictionary<string, string> { ["en"] = "a" });

        var results = (await _sources.Checker().CheckAllAsync("42", 3, [], Ct)).Value;

        results.Select(r => r.Post.Culture).ShouldBe(["en", "ar"]);
        results[1].Findings.Select(f => f.Where.Property).ShouldContain("slug");
        _sources.PostReads.ShouldBe(1);
    }

    private static CheckFindingDto One(Result<CheckResultDto> result, string rule) =>
        result.Value.Findings.Where(f => f.Rule == rule).ShouldHaveSingleItem();
}

/// <summary>Module.Seo's publish check, as Content's publish step asks it.</summary>
public class SeoPublishCheckTests
{
    private readonly TestSources _sources = new() { Post = Good() };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SeoPublishCheck Check => new(_sources.Checker());

    [Fact]
    public async Task A_post_that_keeps_every_rule_passes()
    {
        var result = await Check.CheckAsync(new PublishCheckRequest("42", 3, []), Ct);

        result.Passed.ShouldBeTrue();
        result.Findings.ShouldBeEmpty();
        Check.Key.ShouldBe("seo");
    }

    [Fact]
    public async Task A_finding_at_blocks_stops_publishing_and_says_where()
    {
        _sources.Post = Post(GoodValues().With(("imageAlt", null), ("headline", "Cairo opens metro Line 4 as the city's population passes twenty million people")), GoodBody());

        var result = await Check.CheckAsync(new PublishCheckRequest("42", 3, ["en"]), Ct);

        result.Passed.ShouldBeFalse();
        var block = result.Findings.Single(f => f.Rule == "lead-image-alt");
        block.Level.ShouldBe(PublishCheckLevel.Blocks);
        block.Where.ShouldBe(new PublishFindingWhere(null, "imageAlt", "en"));
        block.Fix.ShouldNotBeNullOrEmpty();
        result.Findings.Single(f => f.Rule == "title-width").Level.ShouldBe(PublishCheckLevel.Warning);
    }

    [Fact]
    public async Task Each_language_published_is_checked()
    {
        _sources.Post = Post(GoodValues(), GoodBody(), translations: [Translation("ar", new() { ["headline"] = "عنوان", ["imageAlt"] = "" })],
            slugs: new Dictionary<string, string> { ["en"] = "a", ["ar"] = "b" });

        var all = await Check.CheckAsync(new PublishCheckRequest("42", 3, []), Ct);
        var english = await Check.CheckAsync(new PublishCheckRequest("42", 3, ["en"]), Ct);

        all.Findings.ShouldContain(f => f.Where!.Culture == "ar" && f.Rule == "lead-image-alt");
        all.Passed.ShouldBeFalse();
        english.Passed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_post_without_a_DynamicFields_kind_has_nothing_to_check()
    {
        _sources.Post = new SourcePost(42, "post.article", 1, "Old body", new SourceDocument(SourceDocument.LegacySchemaId, 1, J(new { title = "Old" }), default, null), null, null);

        (await Check.CheckAsync(new PublishCheckRequest("42", 1, []), Ct)).ShouldBe(PublishCheckResult.Pass);
    }

    [Fact]
    public async Task When_the_post_cannot_be_rendered_the_check_does_not_answer_so_publishing_waits()
    {
        _sources.DynamicFieldsDown = true;

        var e = await Should.ThrowAsync<ProviderProblemException>(() => Check.CheckAsync(new PublishCheckRequest("42", 3, []), Ct));

        e.Message.ShouldBe(SeoCheckProblems.DynamicFieldsDown);
    }

    [Fact]
    public async Task The_reason_the_check_could_not_run_is_in_the_callers_language()
    {
        _sources.DynamicFieldsDown = true;
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ar");
        try
        {
            var e = await Should.ThrowAsync<ProviderProblemException>(() => Check.CheckAsync(new PublishCheckRequest("42", 3, []), Ct));

            e.Message.ShouldBe(Texts.Arabic[SeoCheckProblems.DynamicFieldsDown]);
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    [Fact]
    public void Every_reason_has_its_Arabic() =>
        SeoCheckProblems.All.Where(t => !Texts.Arabic.ContainsKey(t)).ShouldBeEmpty();

    [Fact]
    public void A_missing_field_tells_the_desk_without_naming_it() =>
        SeoCheckProblems.Reason([SeoCheckProblems.NoFieldDetail("post.unknown", 2)]).ShouldBe(SeoCheckProblems.NoField);

    [Fact]
    public void An_unknown_error_gives_a_general_reason_without_its_details() =>
        SeoCheckProblems.Reason(["Post 42 was not found at http://internal:5000."]).ShouldBe(SeoCheckProblems.Unknown);
}

/// <summary>A rule that does what a test says.</summary>
public sealed class FakeRule(string key, Func<CheckContext, IEnumerable<RuleFinding>> check) : IPageRule
{
    public string Key => key;

    public IEnumerable<RuleFinding> Check(CheckContext context, IReadOnlyDictionary<string, int> limits) => check(context);
}
