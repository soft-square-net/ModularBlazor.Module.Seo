using System.Text.Json;
using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using soft.square.net.Content.Contracts;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;

/// <summary>
/// The link graph kept from Content's publication events, through the real DbContext: pages per language, links and their
/// targets, repointing, unpublishing, cornerstones, and the related posts read from it. English and Arabic pages.
/// </summary>
public sealed class LinkGraphTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private readonly SeoDatabase _database = new();
    private readonly FakeContent _content = new();

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Handles one event in its own context and saves, as the inbox does.</summary>
    private async Task PublishAsync(PostPublication published, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var store = new LinkGraphStore(context);
        await Indexer(context, store).IndexAsync(published, Ct);
        await store.SaveAsync(Ct);
    }

    private async Task UnpublishAsync(int postId, int version)
    {
        await using var context = _database.For("acme");
        var store = new LinkGraphStore(context);
        await Indexer(context, store).RemoveAsync(new PostUnpublished(PostId: postId, PublicId: $"p{postId}", Version: version, Reason: null,
            PostKind: "post.news", PressId: null, PrimaryCategoryId: null, Categories: [], UnitId: null, UnitPath: null, PublicPath: null,
            Permalink: null, Addresses: [], Languages: [], OwnerId: null, WriterIds: [], At: Now, By: "u-1"), Ct);
        await store.SaveAsync(Ct);
    }

    private PostIndexer Indexer(SeoDbContext context, ILinkGraphStore store) =>
        new(_content, store, new PolicyReader(new EfRepository<SeoPolicy>(context), new BuiltInRuleCatalog()), new FixedClock(Now),
            NullLoggerFactory.Instance);

    private static PostPublication Published(int id, int version = 1, string? section = "local", params PostAddressRef[] addresses) =>
        new(PostId: id, PublicId: $"p{id}", Version: version, Change: null, PostKind: "post.news", Title: $"Post {id}", PressId: null,
            PrimaryCategoryId: section, Categories: [], UnitId: null, UnitPath: null, PublicPath: $"/p/p{id}", Permalink: null, UrlPrefix: null,
            Addresses: addresses.Length == 0 ? [new PostAddressRef("en", $"/news/post-{id}")] : addresses, RedirectsFrom: [],
            Languages: [.. addresses.Select(a => a.Culture).OfType<string>()], OwnerId: null, WriterIds: [], PublishedAt: Now.AddDays(-id),
            UpdatedAt: Now, By: "u-1");

    private static string Page(string h1, params string[] hrefs) =>
        $"<html><body><h1>{h1}</h1><p>{string.Join(" ", hrefs.Select((h, i) => $"<a href=\"{h}\">link {i}</a>"))}</p></body></html>";

    private async Task<T> ReadAsync<T>(Func<LinkGraphStore, Task<T>> read)
    {
        await using var context = _database.For("acme");
        return await read(new LinkGraphStore(context));
    }

    [Fact]
    public async Task A_published_post_keeps_its_pages_links_and_concepts_and_links_reach_posts_published_later()
    {
        _content.Add(1, concepts: ["q1"], pages: [("en", Page("Line 4 opens", "/news/post-2", "https://www.wikidata.org/wiki/Q85"))]);
        await PublishAsync(Published(1));

        var links = await ReadAsync(s => s.LinksFromAsync(1, Ct));
        links.Select(l => (l.Path, l.TargetPostId)).ShouldBe([("/news/post-2", (int?)null), (null, null)]);

        _content.Add(2, concepts: ["q1"], pages: [("en", Page("Line 3 reopens", "/news/post-1/"))]);
        await PublishAsync(Published(2));

        (await ReadAsync(s => s.LinksFromAsync(1, Ct))).First().TargetPostId.ShouldBe(2); // repointed when post 2 came
        (await ReadAsync(s => s.LinksFromAsync(2, Ct))).Single().TargetPostId.ShouldBe(1);
        (await ReadAsync(s => s.LinksToPostAsync(1, Ct))).Single().PostId.ShouldBe(2);
        (await ReadAsync(s => s.PagesAsync([1], Ct))).Single().Title.ShouldBe("Line 4 opens");
        (await ReadAsync(s => s.PostsNamingAsync(["q1"], 10, Ct))).ShouldBe([1, 2], ignoreOrder: true);
    }

    [Fact]
    public async Task An_English_and_Arabic_post_keeps_a_page_per_language()
    {
        _content.Add(3, concepts: ["q85"], pages:
        [
            ("en", Page("Cairo", "/tag/cairo")),
            ("ar", Page("القاهرة", "/tag/%D8%A7%D9%84%D9%82%D8%A7%D9%87%D8%B1%D8%A9"))
        ]);
        await PublishAsync(Published(3, addresses: [new PostAddressRef("en", "/news/cairo"), new PostAddressRef("ar", "/news/القاهرة")]));

        var pages = await ReadAsync(s => s.PagesAsync([3], Ct));
        pages.Select(p => (p.Culture, p.Path, p.Title)).ShouldBe([("en", "/news/cairo", "Cairo"), ("ar", "/news/القاهرة", "القاهرة")], ignoreOrder: true);
        (await ReadAsync(s => s.LinksFromAsync(3, Ct))).Select(l => (l.Culture, l.Path))
            .ShouldBe([("en", "/tag/cairo"), ("ar", "/tag/القاهرة")], ignoreOrder: true);

        await using var context = _database.For("acme");
        var related = await new IndexedRelatedPosts(new LinkGraphStore(context)).RelatedAsync(
            new RelatedPostsQuery(null, ["q85"], [], [], null, 5, "ar"), Ct);
        related.Single().ShouldSatisfyAllConditions(r => r.Title.ShouldBe("القاهرة"), r => r.Url.ShouldBe("/news/القاهرة"));
    }

    [Fact]
    public async Task Older_events_are_dropped_and_a_newer_one_replaces_the_links()
    {
        _content.Add(1, pages: [("en", Page("v2", "/news/a", "/news/b"))]);
        await PublishAsync(Published(1, version: 2));
        _content.Add(1, pages: [("en", Page("v1", "/news/old"))]);
        await PublishAsync(Published(1, version: 1));
        (await ReadAsync(s => s.LinksFromAsync(1, Ct))).Count.ShouldBe(2);

        _content.Add(1, pages: [("en", Page("v3", "/news/c"))]);
        await PublishAsync(Published(1, version: 3));
        (await ReadAsync(s => s.LinksFromAsync(1, Ct))).Single().Path.ShouldBe("/news/c");
        (await ReadAsync(s => s.PostAsync(1, Ct)))!.Version.ShouldBe(3);
    }

    [Fact]
    public async Task Unpublishing_marks_links_to_the_post_gone_and_drops_its_rows()
    {
        _content.Add(1, pages: [("en", Page("One", "/news/post-2"))]);
        _content.Add(2, pages: [("en", Page("Two"))]);
        await PublishAsync(Published(2));
        await PublishAsync(Published(1));

        await UnpublishAsync(2, 1);

        (await ReadAsync(s => s.PostAsync(2, Ct))).ShouldBeNull();
        (await ReadAsync(s => s.PagesAsync([2], Ct))).ShouldBeEmpty();
        (await ReadAsync(s => s.LinksFromAsync(1, Ct))).Single().Status.ShouldBe(PostLink.Gone);
    }

    [Fact]
    public async Task The_posts_cornerstone_value_marks_it_and_an_editors_mark_is_kept()
    {
        _content.Add(1, cornerstone: true, pages: [("en", Page("One"))]);
        await PublishAsync(Published(1));
        (await ReadAsync(s => s.CornerstoneAsync(1, Ct)))!.Source.ShouldBe(Cornerstone.FromPost);

        _content.Add(1, cornerstone: false, pages: [("en", Page("One"))]);
        await PublishAsync(Published(1, version: 2));
        (await ReadAsync(s => s.CornerstoneAsync(1, Ct))).ShouldBeNull();

        // An editor marks it; the post's value turned off does not unmark it, and unpublishing keeps the mark.
        (await CornerstonesAsync(h => h.Handle(new MarkCornerstoneCommand(1, "the main one"), Ct).AsTask())).Value.Source.ShouldBe(Cornerstone.FromEditor);
        await PublishAsync(Published(1, version: 3));
        await UnpublishAsync(1, 3);
        var listed = (await CornerstonesAsync(h => h.Handle(new ListCornerstonesQuery(null), Ct).AsTask())).Value.Single();
        (listed.PostId, listed.Note, listed.Published).ShouldBe((1, "the main one", false));

        (await CornerstonesAsync(h => h.Handle(new UnmarkCornerstoneCommand(1), Ct).AsTask())).IsSuccess.ShouldBeTrue();
        (await CornerstonesAsync(h => h.Handle(new UnmarkCornerstoneCommand(1), Ct).AsTask())).Status.ShouldBe(ResultStatus.NotFound);
        (await CornerstonesAsync(h => h.Handle(new MarkCornerstoneCommand(9, null), Ct).AsTask())).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task Tenants_keep_their_own_graphs()
    {
        _content.Add(1, pages: [("en", Page("One"))]);
        await PublishAsync(Published(1), "globex");
        (await ReadAsync(s => s.PostAsync(1, Ct))).ShouldBeNull();
    }

    private async Task<T> CornerstonesAsync<T>(Func<CornerstoneHandlers, Task<T>> act)
    {
        await using var context = _database.For("acme");
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("editor");
        return await act(new CornerstoneHandlers(new LinkGraphStore(context), access, new FixedClock(Now)));
    }

    [Fact]
    public async Task A_post_whose_addresses_name_no_language_keeps_its_own_page_and_its_translations()
    {
        // Content names only the translations (ar) and leaves the post's own language (en) to its default page.
        _content.Add(4, concepts: ["q85"], pages:
        [
            ("en", Page("Cairo", "/tag/cairo")),
            ("ar", Page("القاهرة", "/tag/cairo"))
        ]);
        await PublishAsync(Published(4, addresses: [new PostAddressRef(null, "/news/p4")]) with { Languages = ["ar"] });

        (await ReadAsync(s => s.PagesAsync([4], Ct))).Select(p => p.Culture).ShouldBe(["en", "ar"], ignoreOrder: true);
        await using var context = _database.For("acme");
        var related = await new IndexedRelatedPosts(new LinkGraphStore(context)).RelatedAsync(
            new RelatedPostsQuery(null, ["q85"], [], [], null, 5, "en"), Ct);
        related.Single().Title.ShouldBe("Cairo");
    }

    /// <summary>Content's public post and its rendered pages, per post.</summary>
    private sealed class FakeContent : IPublishedPostSource
    {
        private readonly Dictionary<string, (JsonElement Post, Dictionary<string, string> Pages)> _posts = [];
        private readonly Dictionary<string, string> _own = [];

        public void Add(int id, string[]? concepts = null, bool cornerstone = false, params (string Culture, string Html)[] pages)
        {
            var post = JsonSerializer.SerializeToElement(new
            {
                id,
                publicId = $"p{id}",
                document = new { content = new { headline = $"Post {id}", cornerstone } },
                concepts = (concepts ?? []).Select(c => new { id = c, slug = c, labels = Array.Empty<object>(), sameAs = Array.Empty<string>(), from = new[] { "keywords" } }),
                // As Content answers: the translations only (the first page is the post's own language), nothing served
                // from another language.
                languages = pages.Skip(1).Select(p => p.Culture),
                servedLanguages = Array.Empty<string>()
            });
            _posts[$"p{id}"] = (post, pages.ToDictionary(p => p.Culture, p => p.Html));
            _own[$"p{id}"] = pages.Length > 0 ? pages[0].Culture : "en";
        }

        public Task<JsonElement?> PostAsync(string publicId, CancellationToken ct) =>
            Task.FromResult(_posts.TryGetValue(publicId, out var p) ? p.Post : (JsonElement?)null);

        /// <summary>The page in a language; none asked: the post's own, with its language (Content's <c>Content-Language</c>).</summary>
        public Task<PublishedPage?> PageAsync(string publicId, string? culture, CancellationToken ct)
        {
            culture ??= _own.GetValueOrDefault(publicId, "en");
            return Task.FromResult(_posts.TryGetValue(publicId, out var p) && p.Pages.TryGetValue(culture, out var html)
                ? new PublishedPage(html, culture)
                : null);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
