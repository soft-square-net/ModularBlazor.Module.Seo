using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Links;

/// <summary>seo.related's order: pinned, never hidden or itself, then shared concepts, section and recency; pages in the page's language.</summary>
public class RelatedRankingTests
{
    private static readonly DateTimeOffset Day = new(2026, 11, 1, 8, 0, 0, TimeSpan.Zero);

    private static IndexedPost Post(int id, int daysAgo = 0, string? section = "local")
    {
        var post = new IndexedPost(id, $"p{id}");
        post.Update(1, "post.news", $"Post {id}", section, Day.AddDays(-daysAgo), Day.AddDays(-daysAgo), false, Day);
        return post;
    }

    private static readonly IndexedPost[] Posts = [Post(1), Post(2, 1), Post(3, 2), Post(4, 3, "sport"), Post(5, 4), Post(6, 5)];

    private static readonly IndexedPage[] Pages =
    [
        .. Posts.Select(p => new IndexedPage(p.PostId, "en", $"/news/post-{p.PostId}", $"Post {p.PostId}")),
        new IndexedPage(2, "ar", "/news/post-2-ar", "الخبر 2"),
        new IndexedPage(3, "ar", "/news/post-3-ar", "الخبر 3")
    ];

    // Post 1 is the page's own; 2 shares q1; 3 shares q1 and q2; 4 shares q1 (another section); 5 shares nothing; 6 shares q2.
    private static readonly IndexedConcept[] Concepts =
    [
        new(1, "q1", "keywords"), new(1, "q2", "about"),
        new(2, "q1", "keywords"),
        new(3, "q1", "keywords"), new(3, "q2", "about"),
        new(4, "q1", "keywords"),
        new(5, "q9", "keywords"),
        new(6, "q2", "about")
    ];

    private static IReadOnlyList<RelatedPost> Rank(RelatedPostsQuery query) => RelatedRanking.Rank(query,
        [.. Posts.Where(p => query.Pinned.Contains(p.PostId.ToString()) || query.Pinned.Contains(p.PublicId))], Posts, Pages, Concepts);

    [Fact]
    public void Posts_sharing_more_concepts_come_first_then_the_same_section_then_the_newest()
    {
        var related = Rank(new RelatedPostsQuery("1", ["q1", "q2"], [], [], "local", 10, "en"));
        related.Select(r => r.PostId).ShouldBe(["3", "2", "6", "4"]); // 3 shares two; 2 and 6 local (2 newer); 4 sport
        related[0].SharedConcepts.ShouldBe(["q1", "q2"]);
        related.ShouldAllBe(r => !r.Pinned);
        related[0].Url.ShouldBe("/news/post-3");
        related.Select(r => r.PostId).ShouldNotContain("5"); // shares nothing
    }

    [Fact]
    public void Pinned_come_first_in_their_order_hidden_and_the_post_itself_never()
    {
        var related = Rank(new RelatedPostsQuery("p1", ["q1", "q2"], ["p5", "2", "1"], ["3", "p4"], null, 3, "en"));
        related.Select(r => (r.PostId, r.Pinned)).ShouldBe([("5", true), ("2", true), ("6", false)]);
    }

    [Fact]
    public void An_Arabic_page_lists_only_posts_with_an_Arabic_page_and_their_Arabic_titles()
    {
        var related = Rank(new RelatedPostsQuery("1", ["q1", "q2"], [], [], null, 10, "ar-EG"));
        related.Select(r => (r.Title, r.Url)).ShouldBe([("الخبر 3", "/news/post-3-ar"), ("الخبر 2", "/news/post-2-ar")]);
    }

    [Fact]
    public void The_limit_is_kept()
    {
        Rank(new RelatedPostsQuery("1", ["q1", "q2"], ["5"], [], null, 2, "en")).Count.ShouldBe(2);
        Rank(new RelatedPostsQuery(null, [], [], [], null, 5, "en")).ShouldBeEmpty();
    }
}
