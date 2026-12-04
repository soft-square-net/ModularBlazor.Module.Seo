using soft.square.net.Seo.Linking;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Core;

/// <summary>The policy's keyword link settings: starter values, how they are stored, and what may be saved.</summary>
public class LinkingSettingsTests
{
    private static (PolicyDocument Policy, IReadOnlyList<string> Problems) Check(LinkingSettings? linking) =>
        PolicyValidation.Normalize(new PolicyDocument([], new Dictionary<string, PublicationProfile>(), linking), RuleCatalog.Find);

    [Fact]
    public void The_starter_policy_has_the_starter_settings()
    {
        StarterPolicy.Create().Linking.ShouldBe(LinkingSettings.Starter);
        LinkingSettings.Starter.ShouldBe(new LinkingSettings(true, 10, "nofollow", "/tags"));
    }

    [Fact]
    public void The_starter_settings_are_the_libraries_with_tag_pages()
    {
        // Phase 3: the policy starts with Site's tag pages; the library has none (the policy always sends its own prefix).
        var library = KeywordLinkSettings.Starter;
        LinkingSettings.Starter.ShouldBe(new LinkingSettings(library.Enabled, library.MaxLinks, library.Rel, LinkingSettings.StarterTagPrefix));
    }

    [Fact]
    public void A_version_saved_before_them_reads_as_the_starter_settings()
    {
        var old = PolicyJson.Read("""{"rules":[],"profiles":{}}""");
        old.Linking.ShouldBeNull();
        old.EffectiveLinking.ShouldBe(LinkingSettings.Starter);
    }

    [Fact]
    public void They_are_stored_and_read_back()
    {
        var policy = new PolicyDocument([], new Dictionary<string, PublicationProfile>(), new LinkingSettings(false, 4, "nofollow noopener", "/tag"));
        var json = PolicyJson.Write(policy);
        json.ShouldContain("\"linking\":{\"enabled\":false,\"maxLinks\":4,\"rel\":\"nofollow noopener\",\"tagPrefix\":\"/tag\"}");
        PolicyJson.Read(json).Linking.ShouldBe(policy.Linking);
    }

    [Fact]
    public void They_are_written_one_way()
    {
        var (policy, problems) = Check(new LinkingSettings(true, 5, "  NoFollow   noopener nofollow ", "tags/"));
        problems.ShouldBeEmpty();
        policy.Linking.ShouldBe(new LinkingSettings(true, 5, "nofollow noopener", "/tags"));

        Check(new LinkingSettings(true, 5, "  ", "  ")).Policy.Linking.ShouldBe(new LinkingSettings(true, 5, null, null));
        Check(new LinkingSettings(true, 5, null, "/ar/وسم/")).Policy.Linking!.TagPrefix.ShouldBe("/ar/وسم");
    }

    [Fact]
    public void A_policy_without_them_stays_without()
    {
        var (policy, problems) = Check(null);
        problems.ShouldBeEmpty();
        policy.Linking.ShouldBeNull();
    }

    [Theory]
    [InlineData(-1, null, null, "links per post")]
    [InlineData(101, null, null, "links per post")]
    [InlineData(5, "follow", null, "'follow' is not a rel value")]
    [InlineData(5, null, "/", "root")]
    [InlineData(5, null, "/tag?x=1", "not a path")]
    [InlineData(5, null, "/tag#a", "not a path")]
    [InlineData(5, null, "/a//b", "not a path")]
    [InlineData(5, null, "https://example.org/tag", "not a path")]
    [InlineData(5, null, "/my tags", "not a path")]
    public void Wrong_values_are_refused(int maxLinks, string? rel, string? prefix, string problem)
    {
        Check(new LinkingSettings(true, maxLinks, rel, prefix)).Problems.ShouldHaveSingleItem().ShouldContain(problem);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Links_per_post_may_be_0_to_100(int maxLinks)
    {
        Check(new LinkingSettings(true, maxLinks)).Problems.ShouldBeEmpty();
    }

    [Fact]
    public void Saving_a_version_normalizes_them()
    {
        var saved = SeoPolicy.Create(StarterPolicy.Create() with { Linking = new LinkingSettings(true, 3, "NOFOLLOW", "tag") },
            RuleCatalog.Find, "user-1", DateTimeOffset.UnixEpoch, null);
        saved.Read().Linking.ShouldBe(new LinkingSettings(true, 3, "nofollow", "/tag"));
    }
}
