using System.Globalization;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;

/// <summary>
/// The link graph, the index of published posts and the cornerstones over <see cref="SeoDbContext"/> (the tenant filter
/// is the context's). Reads that are only shown are not tracked; the ones a caller changes are.
/// </summary>
public sealed class LinkGraphStore(SeoDbContext db) : ILinkGraphStore
{
    public Task<IndexedPost?> PostAsync(int postId, CancellationToken ct) =>
        db.IndexedPosts.FirstOrDefaultAsync(p => p.PostId == postId, ct);

    public async Task<IReadOnlyList<IndexedPost>> PostsAsync(IReadOnlyCollection<int> postIds, CancellationToken ct)
    {
        if (postIds.Count == 0) return [];
        var ids = postIds.Distinct().ToList();
        return await db.IndexedPosts.AsNoTracking().Where(p => ids.Contains(p.PostId)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<IndexedPost>> PostsByIdsAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var numbers = ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0).Distinct().ToList();
        var publicIds = ids.Distinct(StringComparer.Ordinal).ToList();
        return await db.IndexedPosts.AsNoTracking().Where(p => numbers.Contains(p.PostId) || publicIds.Contains(p.PublicId)).ToListAsync(ct);
    }

    public void Add(IndexedPost post) => db.IndexedPosts.Add(post);

    public async Task ReplaceAsync(int postId, IReadOnlyList<IndexedPage> pages, IReadOnlyList<IndexedConcept> concepts, IReadOnlyList<PostLink> links,
        CancellationToken ct)
    {
        db.IndexedPages.RemoveRange(await db.IndexedPages.Where(p => p.PostId == postId).ToListAsync(ct));
        db.IndexedConcepts.RemoveRange(await db.IndexedConcepts.Where(c => c.PostId == postId).ToListAsync(ct));
        db.Links.RemoveRange(await db.Links.Where(l => l.PostId == postId).ToListAsync(ct));
        db.IndexedPages.AddRange(pages);
        db.IndexedConcepts.AddRange(concepts);
        db.Links.AddRange(links);
    }

    public async Task RemoveAsync(int postId, CancellationToken ct)
    {
        await ReplaceAsync(postId, [], [], [], ct);
        if (await PostAsync(postId, ct) is { } post) db.IndexedPosts.Remove(post);
    }

    public async Task<IReadOnlyDictionary<string, int>> PostsByPathAsync(IReadOnlyCollection<string> paths, CancellationToken ct)
    {
        if (paths.Count == 0) return new Dictionary<string, int>();
        var list = paths.Distinct(StringComparer.Ordinal).ToList();
        var pages = await db.IndexedPages.AsNoTracking().Where(p => list.Contains(p.Path)).Select(p => new { p.Path, p.PostId }).ToListAsync(ct);
        return pages.GroupBy(p => p.Path, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().PostId, StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<PostLink>> LinksToPathsAsync(IReadOnlyCollection<string> paths, CancellationToken ct)
    {
        if (paths.Count == 0) return [];
        var list = paths.Distinct(StringComparer.Ordinal).ToList();
        return await db.Links.Where(l => l.Path != null && list.Contains(l.Path)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PostLink>> LinksToPostAsync(int postId, CancellationToken ct) =>
        await db.Links.Where(l => l.TargetPostId == postId).OrderBy(l => l.PostId).ThenBy(l => l.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<PostLink>> LinksFromAsync(int postId, CancellationToken ct) =>
        await db.Links.AsNoTracking().Where(l => l.PostId == postId).OrderBy(l => l.Culture).ThenBy(l => l.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<IndexedPage>> PagesAsync(IReadOnlyCollection<int> postIds, CancellationToken ct)
    {
        if (postIds.Count == 0) return [];
        var ids = postIds.Distinct().ToList();
        return await db.IndexedPages.AsNoTracking().Where(p => ids.Contains(p.PostId)).OrderBy(p => p.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<IndexedConcept>> ConceptsAsync(IReadOnlyCollection<int> postIds, CancellationToken ct)
    {
        if (postIds.Count == 0) return [];
        var ids = postIds.Distinct().ToList();
        return await db.IndexedConcepts.AsNoTracking().Where(c => ids.Contains(c.PostId)).OrderBy(c => c.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<int>> PostsNamingAsync(IReadOnlyCollection<string> conceptIds, int take, CancellationToken ct)
    {
        if (conceptIds.Count == 0) return [];
        var ids = conceptIds.Distinct(StringComparer.Ordinal).ToList();
        var naming = db.IndexedConcepts.Where(c => ids.Contains(c.ConceptId)).Select(c => c.PostId).Distinct();
        return await db.IndexedPosts.AsNoTracking().Where(p => naming.Contains(p.PostId))
            .OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.PostId).Take(take).Select(p => p.PostId).ToListAsync(ct);
    }

    public async Task<int> PostsNamingCountAsync(string conceptId, string language, CancellationToken ct)
    {
        var id = conceptId.Trim();
        var lang = language.Trim().ToLowerInvariant();
        var regional = lang + "-";
        var naming = db.IndexedConcepts.Where(c => c.ConceptId == id).Select(c => c.PostId);
        var inLanguage = db.IndexedPages.Where(p => p.Culture == lang || p.Culture == "" || p.Culture.StartsWith(regional)).Select(p => p.PostId);
        return await db.IndexedPosts.AsNoTracking().Where(p => naming.Contains(p.PostId) && inLanguage.Contains(p.PostId)).CountAsync(ct);
    }

    public async Task<IReadOnlyList<string>> NamedConceptsAsync(int take, CancellationToken ct)
    {
        var published = db.IndexedPosts.Select(p => p.PostId);
        return await db.IndexedConcepts.AsNoTracking().Where(c => published.Contains(c.PostId))
            .GroupBy(c => c.ConceptId).Select(g => new { Id = g.Key, Posts = g.Select(c => c.PostId).Distinct().Count() })
            .OrderByDescending(g => g.Posts).ThenBy(g => g.Id).Take(take).Select(g => g.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> SectionsAsync(int take, CancellationToken ct) =>
        await db.IndexedPosts.AsNoTracking().Where(p => p.Section != null)
            .GroupBy(p => p.Section!).Select(g => new { Section = g.Key, Posts = g.Count() })
            .OrderByDescending(g => g.Posts).ThenBy(g => g.Section).Take(take).Select(g => g.Section).ToListAsync(ct);

    public async Task<IReadOnlyList<int>> PostsInSectionAsync(string section, int take, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(section)) return [];
        var s = section.Trim();
        return await db.IndexedPosts.AsNoTracking().Where(p => p.Section == s)
            .OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.PostId).Take(take).Select(p => p.PostId).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<int>> PostsTitledAsync(string text, int take, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var t = text.Trim();
        var titled = db.IndexedPages.Where(p => p.Title.Contains(t)).Select(p => p.PostId).Distinct();
        return await db.IndexedPosts.AsNoTracking().Where(p => titled.Contains(p.PostId))
            .OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.PostId).Take(take).Select(p => p.PostId).ToListAsync(ct);
    }

    public async Task<(IReadOnlyList<IndexedPost> Posts, int Total)> OrphansAsync(int skip, int take, CancellationToken ct)
    {
        var orphans = db.IndexedPosts.AsNoTracking()
            .Where(p => !db.Links.Any(l => l.TargetPostId == p.PostId && l.PostId != p.PostId));
        var total = await orphans.CountAsync(ct);
        var page = await orphans.OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.PostId).Skip(skip).Take(take).ToListAsync(ct);
        return (page, total);
    }

    public Task<Cornerstone?> CornerstoneAsync(int postId, CancellationToken ct) =>
        db.Cornerstones.FirstOrDefaultAsync(c => c.PostId == postId, ct);

    public async Task<IReadOnlyList<Cornerstone>> CornerstonesAsync(CancellationToken ct) =>
        await db.Cornerstones.AsNoTracking().OrderByDescending(c => c.MarkedAt).ToListAsync(ct);

    public void Add(Cornerstone cornerstone) => db.Cornerstones.Add(cornerstone);

    public void Remove(Cornerstone cornerstone) => db.Cornerstones.Remove(cornerstone);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
