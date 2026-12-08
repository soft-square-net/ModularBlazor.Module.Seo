using soft.square.net.WebApi.Modules.Seo.Core;
using System.Globalization;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Links;

/// <summary>
/// The related posts of a post (<c>seo.related</c>; operations.md, "Related posts"), from the index of published posts:
/// <list type="number">
/// <item>the posts its editors pinned (<c>relatedPinned</c>), in their order;</item>
/// <item>then published posts sharing its concepts: more concepts shared first, then the same section, then newest;</item>
/// </list>
/// never the post itself, a hidden post (<c>relatedHidden</c>), or a post without a page in the page's language. Ids are
/// Content's post ids or public ids.
/// </summary>
public static class RelatedRanking
{
    public static IReadOnlyList<RelatedPost> Rank(RelatedPostsQuery query, IReadOnlyList<IndexedPost> pinned, IReadOnlyList<IndexedPost> candidates,
        IReadOnlyList<IndexedPage> pages, IReadOnlyList<IndexedConcept> concepts)
    {
        var limit = Math.Clamp(query.Limit, 1, RelatedPostsQuery.MaxLimit);
        var hidden = new HashSet<string>(query.Hidden ?? [], StringComparer.OrdinalIgnoreCase);
        var self = query.PostId?.Trim();
        bool Excluded(IndexedPost p) =>
            hidden.Contains(Id(p)) || hidden.Contains(p.PublicId)
            || (self is { Length: > 0 } && (string.Equals(Id(p), self, StringComparison.OrdinalIgnoreCase) || string.Equals(p.PublicId, self, StringComparison.OrdinalIgnoreCase)));
        var pagesOf = pages.ToLookup(p => p.PostId);
        var wanted = new HashSet<string>(query.Concepts ?? [], StringComparer.Ordinal);
        var conceptsOf = concepts.ToLookup(c => c.PostId);

        var result = new List<RelatedPost>();
        var taken = new HashSet<int>();
        foreach (var id in query.Pinned ?? [])
        {
            var post = pinned.FirstOrDefault(p => string.Equals(Id(p), id, StringComparison.OrdinalIgnoreCase)
                                                  || string.Equals(p.PublicId, id, StringComparison.OrdinalIgnoreCase));
            if (post is null || Excluded(post) || !taken.Add(post.PostId)) continue;
            if (PageIn(pagesOf[post.PostId], query.Culture) is not { } page) continue;
            result.Add(Item(post, page, true, Shared(conceptsOf[post.PostId], wanted)));
            if (result.Count == limit) return result;
        }

        var ranked = candidates
            .Where(p => !taken.Contains(p.PostId) && !Excluded(p))
            .Select(p => (Post: p, Shared: Shared(conceptsOf[p.PostId], wanted), Page: PageIn(pagesOf[p.PostId], query.Culture)))
            .Where(x => x.Shared.Count > 0 && x.Page is not null)
            .OrderByDescending(x => x.Shared.Count)
            .ThenByDescending(x => query.Section is { Length: > 0 } s && string.Equals(x.Post.Section, s, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(x => x.Post.PublishedAt)
            .ThenByDescending(x => x.Post.PostId);
        foreach (var (post, shared, page) in ranked)
        {
            if (!taken.Add(post.PostId)) continue;
            result.Add(Item(post, page!, false, shared));
            if (result.Count == limit) break;
        }
        return result;
    }

    /// <summary>
    /// The post's page in a language: that language's, else the same primary language's, else a page without a language;
    /// no language asked: the first.
    /// </summary>
    public static IndexedPage? PageIn(IEnumerable<IndexedPage> pages, string? culture)
    {
        var list = pages.ToList();
        if (string.IsNullOrWhiteSpace(culture)) return list.FirstOrDefault();
        var c = culture.Trim().ToLowerInvariant();
        var primary = c.Split('-')[0];
        return list.FirstOrDefault(p => p.Culture == c)
               ?? list.FirstOrDefault(p => p.Culture.Split('-')[0] == primary)
               ?? list.FirstOrDefault(p => p.Culture.Length == 0);
    }

    private static IReadOnlyList<string> Shared(IEnumerable<IndexedConcept> of, HashSet<string> wanted) =>
        [.. of.Select(c => c.ConceptId).Where(wanted.Contains).Distinct(StringComparer.Ordinal)];

    private static RelatedPost Item(IndexedPost post, IndexedPage page, bool pinned, IReadOnlyList<string> shared) =>
        new(Id(post), post.PublicId, page.Title.Length > 0 ? page.Title : post.Title, page.Path, post.PublishedAt, pinned, shared);

    private static string Id(IndexedPost p) => p.PostId.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The related posts from the module's own index: the in-process <see cref="IRelatedPostSource"/> the check's render uses,
/// and the answer of <c>GET /api/seo/related</c> for every other host.
/// </summary>
public sealed class IndexedRelatedPosts(ILinkGraphStore store) : IRelatedPostSource
{
    /// <summary>The most candidate posts read for one list (those naming the post's concepts, newest first).</summary>
    public const int MaxCandidates = 300;

    public const int MaxIds = 50;

    public async Task<IReadOnlyList<RelatedPost>> RelatedAsync(RelatedPostsQuery query, CancellationToken ct)
    {
        var concepts = (query.Concepts ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.Ordinal).Take(MaxIds).ToList();
        var pinnedIds = (query.Pinned ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Take(MaxIds).ToList();
        var pinned = pinnedIds.Count == 0 ? [] : await store.PostsByIdsAsync(pinnedIds, ct);
        var candidateIds = concepts.Count == 0 ? [] : await store.PostsNamingAsync(concepts, MaxCandidates, ct);
        var candidates = candidateIds.Count == 0 ? [] : await store.PostsAsync(candidateIds, ct);
        var ids = pinned.Select(p => p.PostId).Concat(candidateIds).Distinct().ToList();
        if (ids.Count == 0) return [];
        var pages = await store.PagesAsync(ids, ct);
        var named = await store.ConceptsAsync(ids, ct);
        return RelatedRanking.Rank(query with { Concepts = concepts, Pinned = pinnedIds }, pinned, candidates, pages, named);
    }
}

/// <summary><c>GET /api/seo/related</c>: the related posts for a post's page (anonymous: published posts only).</summary>
public sealed record GetRelatedPostsQuery(RelatedPostsQuery Query) : IQuery<Result<IReadOnlyList<RelatedPost>>>;

public sealed class GetRelatedPostsHandler(IndexedRelatedPosts related) : IQueryHandler<GetRelatedPostsQuery, Result<IReadOnlyList<RelatedPost>>>
{
    public async ValueTask<Result<IReadOnlyList<RelatedPost>>> Handle(GetRelatedPostsQuery request, CancellationToken ct)
    {
        var q = request.Query;
        if (q.Limit is < 1 or > RelatedPostsQuery.MaxLimit)
            return Result<IReadOnlyList<RelatedPost>>.Invalid(new ValidationError("limit", Texts.T("Ask for 1 to {0} posts.", RelatedPostsQuery.MaxLimit)));
        if (q.Concepts.Count > IndexedRelatedPosts.MaxIds || q.Pinned.Count > IndexedRelatedPosts.MaxIds || q.Hidden.Count > IndexedRelatedPosts.MaxIds)
            return Result<IReadOnlyList<RelatedPost>>.Invalid(new ValidationError("concept", Texts.T("Name at most {0} concepts, pinned and hidden posts each.", IndexedRelatedPosts.MaxIds)));
        return Result<IReadOnlyList<RelatedPost>>.Success(await related.RelatedAsync(q, ct));
    }
}
