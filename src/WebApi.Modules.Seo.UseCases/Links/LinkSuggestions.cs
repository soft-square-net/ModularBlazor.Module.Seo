using soft.square.net.WebApi.Modules.Seo.Core;
using System.Globalization;
using Microsoft.Extensions.Options;
using soft.square.net.Seo.Linking;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Links;

/// <summary>A published post the editor could link to, and why.</summary>
/// <param name="Cornerstone">It is a cornerstone (marked by an editor or by its own value).</param>
/// <param name="Shared">The asked concepts it names too.</param>
/// <param name="TitleMatch">Its title has the selected words (whole words, matched like keyword links).</param>
/// <param name="Reasons">Why, in the caller's language.</param>
public sealed record LinkSuggestionDto(
    int PostId,
    string PublicId,
    string Title,
    string Path,
    DateTimeOffset PublishedAt,
    bool Cornerstone,
    IReadOnlyList<string> Shared,
    bool TitleMatch,
    IReadOnlyList<string> Reasons);

/// <summary>
/// <c>GET /links/suggest</c>: what "Link to…" lists while writing (operations.md, "Link suggestions while writing").
/// </summary>
/// <param name="PostId">The post being written (Content's id): never suggested, and the posts its published pages already link to are left out; its indexed concepts are used when none are given.</param>
/// <param name="Text">The selected words: posts whose title has them rank higher (and are found without a shared concept).</param>
/// <param name="Concepts">The post's concepts as the editor has them now (its draft may differ from what is published).</param>
/// <param name="Culture">The page language: only posts with a page in it, with that page's title and address.</param>
public sealed record LinkSuggestionsQuery(int? PostId, string? Text, IReadOnlyList<string> Concepts, string? Culture, int Limit = LinkSuggestionsQuery.DefaultLimit)
    : IQuery<Result<IReadOnlyList<LinkSuggestionDto>>>
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 30;
    public const int MaxTextLength = 200;
}

/// <summary>
/// Ranks the posts to link to: <b>cornerstones first</b> (those sharing a concept or matching the words), then posts
/// sharing more of the concepts, a title that has the selected words, then the newest (operations.md: "ranked by shared
/// concepts, a headline that matches the selection, cornerstone posts first, and recency").
/// </summary>
public static class LinkRanking
{
    /// <summary>The newest posts read per concept list, and per title search.</summary>
    public const int MaxCandidates = 300;

    public static IReadOnlyList<LinkSuggestionDto> Rank(IReadOnlyList<IndexedPost> candidates, IReadOnlyList<IndexedPage> pages,
        IReadOnlyList<IndexedConcept> concepts, IReadOnlySet<int> cornerstones, IReadOnlyCollection<string> wanted, string? text, string? culture,
        IReadOnlySet<int> excluded, int limit)
    {
        var pagesOf = pages.ToLookup(p => p.PostId);
        var conceptsOf = concepts.ToLookup(c => c.PostId);
        var want = wanted.ToHashSet(StringComparer.Ordinal);
        var words = string.IsNullOrWhiteSpace(text) ? null : new LabelIndex([(0, text.Trim())], culture);
        return [.. candidates
            .Where(p => !excluded.Contains(p.PostId))
            .Select(p =>
            {
                var page = RelatedRanking.PageIn(pagesOf[p.PostId], culture);
                var shared = conceptsOf[p.PostId].Select(c => c.ConceptId).Where(want.Contains).Distinct(StringComparer.Ordinal).ToList();
                var title = page is null ? "" : page.Title.Length > 0 ? page.Title : p.Title;
                var match = words is not null && words.Find(title).Any();
                return (Post: p, Page: page, Title: title, Shared: shared, Match: match, Corner: cornerstones.Contains(p.PostId));
            })
            .Where(x => x.Page is not null && (x.Shared.Count > 0 || x.Match))
            .OrderByDescending(x => x.Corner)
            .ThenByDescending(x => x.Shared.Count + (x.Match ? 2 : 0))
            .ThenByDescending(x => x.Post.PublishedAt)
            .ThenByDescending(x => x.Post.PostId)
            .Take(Math.Clamp(limit, 1, LinkSuggestionsQuery.MaxLimit))
            .Select(x => new LinkSuggestionDto(x.Post.PostId, x.Post.PublicId, x.Title, x.Page!.Path, x.Post.PublishedAt, x.Corner, x.Shared, x.Match,
                Reasons(x.Corner, x.Shared.Count, x.Match)))];
    }

    private static IReadOnlyList<string> Reasons(bool cornerstone, int shared, bool match)
    {
        var reasons = new List<string>();
        if (cornerstone) reasons.Add(SuggestionWords.Say("Cornerstone", "مقال أساسي"));
        if (shared == 1) reasons.Add(SuggestionWords.Say("Shares a concept", "يشترك في مفهوم"));
        else if (shared > 1) reasons.Add(SuggestionWords.Say("Shares {0} concepts", "يشترك في {0} مفاهيم", shared));
        if (match) reasons.Add(SuggestionWords.Say("Its headline has these words", "عنوانه فيه هذه الكلمات"));
        return reasons;
    }
}

public sealed class LinkSuggestionsHandler(ILinkGraphStore store) : IQueryHandler<LinkSuggestionsQuery, Result<IReadOnlyList<LinkSuggestionDto>>>
{
    public async ValueTask<Result<IReadOnlyList<LinkSuggestionDto>>> Handle(LinkSuggestionsQuery query, CancellationToken ct)
    {
        if (query.Limit is < 1 or > LinkSuggestionsQuery.MaxLimit)
            return Result<IReadOnlyList<LinkSuggestionDto>>.Invalid(new ValidationError("limit", Texts.T("Ask for 1 to {0} posts.", LinkSuggestionsQuery.MaxLimit)));
        if (query.Text is { Length: > LinkSuggestionsQuery.MaxTextLength })
            return Result<IReadOnlyList<LinkSuggestionDto>>.Invalid(new ValidationError("text", Texts.T("Select at most {0} characters.", LinkSuggestionsQuery.MaxTextLength)));
        if (query.Concepts.Count > IndexedRelatedPosts.MaxIds)
            return Result<IReadOnlyList<LinkSuggestionDto>>.Invalid(new ValidationError("concept", Texts.T("Name at most {0} concepts.", IndexedRelatedPosts.MaxIds)));

        var concepts = query.Concepts.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var excluded = new HashSet<int>();
        if (query.PostId is > 0 and var self)
        {
            excluded.Add(self);
            if (concepts.Count == 0) concepts = [.. (await store.ConceptsAsync([self], ct)).Select(c => c.ConceptId).Distinct(StringComparer.Ordinal)];
            foreach (var link in await store.LinksFromAsync(self, ct))
                if (link.TargetPostId is { } target) excluded.Add(target);
        }
        var text = string.IsNullOrWhiteSpace(query.Text) ? null : query.Text.Trim();
        if (concepts.Count == 0 && text is null) return Result<IReadOnlyList<LinkSuggestionDto>>.Success([]);

        var ids = new List<int>();
        if (concepts.Count > 0) ids.AddRange(await store.PostsNamingAsync(concepts, LinkRanking.MaxCandidates, ct));
        if (text is not null) ids.AddRange(await store.PostsTitledAsync(text, LinkRanking.MaxCandidates, ct));
        var cornerstones = (await store.CornerstonesAsync(ct)).Select(c => c.PostId).ToHashSet();
        ids.AddRange(cornerstones); // an old cornerstone is past the newest candidates, and still first
        ids = [.. ids.Distinct().Where(id => !excluded.Contains(id))];
        if (ids.Count == 0) return Result<IReadOnlyList<LinkSuggestionDto>>.Success([]);

        var posts = await store.PostsAsync(ids, ct);
        var pages = await store.PagesAsync(ids, ct);
        var named = await store.ConceptsAsync(ids, ct);
        return Result<IReadOnlyList<LinkSuggestionDto>>.Success(
            LinkRanking.Rank(posts, pages, named, cornerstones, concepts, text, query.Culture, excluded, query.Limit));
    }
}

/// <summary>A post of the orphan report: a published post no other post links to, and posts that could link to it.</summary>
public sealed record OrphanDto(
    int PostId,
    string PublicId,
    string Title,
    string? Path,
    DateTimeOffset PublishedAt,
    bool Cornerstone,
    IReadOnlyList<CouldLinkDto> CouldLinkHere);

/// <summary>A published post that shares concepts with an orphan and does not link to it yet.</summary>
public sealed record CouldLinkDto(int PostId, string PublicId, string Title, string? Path, int Shared);

/// <summary>One page of the orphan report, and how many orphans there are.</summary>
public sealed record OrphanReportDto(IReadOnlyList<OrphanDto> Items, int Page, int PageSize, int Total);

/// <summary><c>GET /reports/orphans</c>: the orphan report (operations.md, "Orphan report"), newest first. Needs <c>seo.reports</c>.</summary>
public sealed record OrphanReportQuery(int Page = 1, int PageSize = 20, string? Culture = null) : IQuery<Result<OrphanReportDto>>;

public sealed class OrphanReportHandler(ILinkGraphStore store, IOptions<SeoOptions> options) : IQueryHandler<OrphanReportQuery, Result<OrphanReportDto>>
{
    /// <summary>"Posts that could link here", per orphan.</summary>
    public const int CouldLink = 3;

    /// <summary>The newest posts naming an orphan's concepts that are read to find them.</summary>
    public const int CouldLinkCandidates = 30;

    public async ValueTask<Result<OrphanReportDto>> Handle(OrphanReportQuery query, CancellationToken ct)
    {
        var max = Math.Max(1, options.Value.MaxPageSize);
        if (query.Page < 1) return Result<OrphanReportDto>.Invalid(new ValidationError("page", Texts.T("The page starts at 1.")));
        if (query.PageSize < 1 || query.PageSize > max) return Result<OrphanReportDto>.Invalid(new ValidationError("pageSize", Texts.T("The page size is 1 to {0}.", max)));

        var (orphans, total) = await store.OrphansAsync((query.Page - 1) * query.PageSize, query.PageSize, ct);
        if (orphans.Count == 0) return new OrphanReportDto([], query.Page, query.PageSize, total);
        var ids = orphans.Select(o => o.PostId).ToList();
        var pages = (await store.PagesAsync(ids, ct)).ToLookup(p => p.PostId);
        var concepts = (await store.ConceptsAsync(ids, ct)).ToLookup(c => c.PostId);
        var cornerstones = (await store.CornerstonesAsync(ct)).Select(c => c.PostId).ToHashSet();

        var items = new List<OrphanDto>(orphans.Count);
        foreach (var orphan in orphans)
        {
            var page = RelatedRanking.PageIn(pages[orphan.PostId], query.Culture);
            var own = concepts[orphan.PostId].Select(c => c.ConceptId).Distinct(StringComparer.Ordinal).ToList();
            items.Add(new OrphanDto(orphan.PostId, orphan.PublicId, page is { Title.Length: > 0 } ? page.Title : orphan.Title, page?.Path,
                orphan.PublishedAt, cornerstones.Contains(orphan.PostId), await CouldLinkAsync(orphan.PostId, own, query.Culture, ct)));
        }
        return new OrphanReportDto(items, query.Page, query.PageSize, total);
    }

    /// <summary>The posts sharing most of an orphan's concepts (then the newest), with a page in the language; an orphan has no links to it, so none links yet.</summary>
    private async Task<IReadOnlyList<CouldLinkDto>> CouldLinkAsync(int postId, IReadOnlyList<string> concepts, string? culture, CancellationToken ct)
    {
        if (concepts.Count == 0) return [];
        var ids = (await store.PostsNamingAsync(concepts, CouldLinkCandidates, ct)).Where(id => id != postId).ToList();
        if (ids.Count == 0) return [];
        var posts = (await store.PostsAsync(ids, ct)).ToDictionary(p => p.PostId);
        var pages = (await store.PagesAsync(ids, ct)).ToLookup(p => p.PostId);
        var named = (await store.ConceptsAsync(ids, ct)).ToLookup(c => c.PostId);
        var want = concepts.ToHashSet(StringComparer.Ordinal);
        return [.. ids.Where(posts.ContainsKey)
            .Select(id => (Post: posts[id], Page: RelatedRanking.PageIn(pages[id], culture), Shared: named[id].Select(c => c.ConceptId).Where(want.Contains).Distinct(StringComparer.Ordinal).Count()))
            .Where(x => x.Page is not null && x.Shared > 0)
            .OrderByDescending(x => x.Shared).ThenByDescending(x => x.Post.PublishedAt).ThenByDescending(x => x.Post.PostId)
            .Take(CouldLink)
            .Select(x => new CouldLinkDto(x.Post.PostId, x.Post.PublicId, x.Page!.Title.Length > 0 ? x.Page.Title : x.Post.Title, x.Page.Path, x.Shared))];
    }
}
