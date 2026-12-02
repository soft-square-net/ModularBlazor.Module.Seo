namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Core;

/// <summary>Saving a tenant's policy as numbered versions.</summary>
public class SeoPolicyTests
{
    private static readonly PolicyDocument Starter = StarterPolicy.Create();

    private static PolicyDocument With(SeoLevel headline) =>
        Starter with { Rules = [.. Starter.Rules.Select(r => r.Rule == "headline-required" ? r with { Level = headline } : r)] };

    [Fact]
    public void The_first_save_is_version_1()
    {
        var policy = SeoPolicy.Create(Starter, RuleCatalog.Find, "user-1", TestClock.Start, "  First policy ");

        policy.Version.ShouldBe(1);
        policy.UpdatedBy.ShouldBe("user-1");
        policy.UpdatedAt.ShouldBe(TestClock.Start);
        var version = policy.Versions.ShouldHaveSingleItem();
        version.Number.ShouldBe(1);
        version.Comment.ShouldBe("First policy");
        version.Document.ShouldBe(policy.Document);
        PolicyJson.Write(policy.Read()).ShouldBe(PolicyJson.Write(Starter));
    }

    [Fact]
    public void Each_save_is_one_version_more_and_keeps_the_last()
    {
        var policy = SeoPolicy.Create(Starter, RuleCatalog.Find, "user-1", TestClock.Start, null);

        var second = policy.Save(1, With(SeoLevel.Warning), RuleCatalog.Find, "user-2", TestClock.Start.AddHours(1), " ");

        second.Number.ShouldBe(2);
        second.Comment.ShouldBeNull();
        policy.Version.ShouldBe(2);
        policy.UpdatedBy.ShouldBe("user-2");
        policy.Read().Rules.Single(r => r.Rule == "headline-required").Level.ShouldBe(SeoLevel.Warning);
        policy.Versions.Select(v => v.Number).ShouldBe([1, 2]);
        policy.Versions.First().Read().Rules.Single(r => r.Rule == "headline-required").Level.ShouldBe(SeoLevel.Blocks);
    }

    [Fact]
    public void A_save_based_on_an_older_version_is_refused()
    {
        var policy = SeoPolicy.Create(Starter, RuleCatalog.Find, "user-1", TestClock.Start, null);
        policy.Save(1, With(SeoLevel.Warning), RuleCatalog.Find, "user-2", TestClock.Start, null);

        var refused = Should.Throw<DomainException>(() => policy.Save(1, With(SeoLevel.Off), RuleCatalog.Find, "user-1", TestClock.Start, null));

        refused.Message.ShouldContain("you had version 1, it is now 2");
        policy.Version.ShouldBe(2);
    }

    [Fact]
    public void An_invalid_policy_or_a_long_comment_is_refused()
    {
        var bad = new PolicyDocument([new RuleSetting("slug-length", SeoLevel.Warning, new Dictionary<string, int> { ["words"] = 3 })],
            new Dictionary<string, PublicationProfile>());

        Should.Throw<DomainException>(() => SeoPolicy.Create(bad, RuleCatalog.Find, "user-1", TestClock.Start, null))
            .Message.ShouldContain("has no limit 'words'");
        Should.Throw<DomainException>(() => SeoPolicy.Create(Starter, RuleCatalog.Find, "user-1", TestClock.Start, new string('c', 501)));
        Should.Throw<DomainException>(() => SeoPolicy.Create(Starter, RuleCatalog.Find, " ", TestClock.Start, null));
    }

    [Fact]
    public void The_stored_policy_is_the_normalized_one()
    {
        var policy = SeoPolicy.Create(
            new PolicyDocument([new RuleSetting("Image-Alt", SeoLevel.Warning)],
                new Dictionary<string, PublicationProfile> { ["AR"] = new(Name: " الجريدة ", XHandle: "aljarida") }),
            RuleCatalog.Find, "user-1", TestClock.Start, null);

        policy.Document.ShouldBe("""{"rules":[{"rule":"image-alt","level":"warning"}],"profiles":{"ar":{"name":"الجريدة","xHandle":"@aljarida"}}}""");
        policy.Read().Profiles["ar"].Name.ShouldBe("الجريدة");
    }
}
