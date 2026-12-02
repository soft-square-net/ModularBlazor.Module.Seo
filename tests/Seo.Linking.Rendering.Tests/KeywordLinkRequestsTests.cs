using System.Text.Json;

namespace soft.square.net.Seo.Linking.Rendering.Tests;

/// <summary>The request built from Content's public post (Content #38's <c>concepts</c> and <c>linking</c>).</summary>
public sealed class KeywordLinkRequestsTests
{
    /// <summary>Content's public post, as <c>GET /api/content/public/{publicId}</c> writes it (camelCase).</summary>
    private const string PublicPost = """
        {
          "id": 42, "publicId": "abc", "title": "Cairo Metro opens Line 4",
          "document": { "schemaId": "post.news", "schemaVersion": 1,
                        "content": { "headline": "Cairo Metro opens Line 4", "keywords": ["1", "2", "3"], "keywordLinkExceptions": ["3"] } },
          "concepts": [
            { "id": "1", "slug": "cairo-metro", "labels": [ { "language": "en", "name": "Cairo Metro", "alternates": ["the Metro"] },
                                                         { "language": "ar", "name": "مترو القاهرة", "alternates": [] } ],
              "sameAs": ["https://www.wikidata.org/wiki/Q1"], "from": ["keywords"] },
            { "id": "2", "slug": "egypt", "labels": [ { "language": "en", "name": "Egypt", "alternates": [] } ],
              "sameAs": [], "from": ["about"] },
            { "id": "3", "slug": "giza", "labels": [ { "language": "en", "name": "Giza", "alternates": [] } ], "sameAs": [], "from": ["mentions"] }
          ],
          "linking": { "enabled": true, "maxLinks": 10, "rel": "nofollow", "tagPrefix": null, "concepts": [], "policyVersion": 7 }
        }
        """;

    private static JsonElement Post(string json = PublicPost) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Reads_the_public_posts_concepts_linking_and_values()
    {
        var request = KeywordLinkRequests.FromPublicPost(Post(), "en")!;

        request.Culture.ShouldBe("en");
        request.Concepts.Select(c => c.Label).ShouldBe(["Cairo Metro", "Egypt", "Giza"]);
        request.Concepts[0].AlternativeLabels.ShouldBe(["the Metro"]);
        request.Concepts[0].SameAs.ShouldBe(["https://www.wikidata.org/wiki/Q1"]);
        request.Settings.ShouldBe(new KeywordLinkSettings(true, 10, "nofollow", null));
        request.PostKeywordLinks.ShouldBeTrue();
        request.Exceptions.ShouldBe(["3"]);
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("ar-EG")]
    public void Takes_the_names_of_the_pages_language_and_leaves_out_concepts_without_them(string culture)
    {
        var request = KeywordLinkRequests.FromPublicPost(Post(), culture)!;
        request.Concepts.Select(c => (c.Id, c.Label)).ShouldBe([("1", "مترو القاهرة")]); // Egypt and Giza have no Arabic name
    }

    [Fact]
    public void The_policys_kinds_of_concepts_filter_by_how_the_post_names_them()
    {
        var concepts = Post().GetProperty("concepts").Deserialize<List<PostConcept>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var request = KeywordLinkRequests.For("en", concepts, new PostLinking(true, 10, "nofollow", null, ["about", "mentions"]))!;
        request.Concepts.Select(c => c.Id).ShouldBe(["2", "3"]);
    }

    [Fact]
    public void Without_linking_settings_there_is_no_request()
    {
        KeywordLinkRequests.FromPublicPost(Post(PublicPost.Replace("\"linking\": {", "\"linking\": null, \"x\": {")), "en").ShouldBeNull();
        KeywordLinkRequests.For("en", [Pages.Metro], null).ShouldBeNull();
    }

    [Fact]
    public void The_posts_switch_reads_false_only_when_it_says_so()
    {
        KeywordLinkRequests.PostSwitch(default).ShouldBeTrue();
        KeywordLinkRequests.PostSwitch(Pages.J(new { keywordLinks = true })).ShouldBeTrue();
        KeywordLinkRequests.PostSwitch(Pages.J(new { keywordLinks = false })).ShouldBeFalse();
        KeywordLinkRequests.PostSwitch(Pages.J(new { keywordLinks = "false" })).ShouldBeFalse();
    }

    [Fact]
    public void A_policy_limit_below_zero_reads_as_none()
    {
        KeywordLinkRequests.For("en", [Pages.Metro], new PostLinking(true, -3, null, null))!.Settings.MaxLinks.ShouldBe(0);
    }
}
