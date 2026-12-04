using System.Text.Json;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Links;

/// <summary>
/// The link graph, the index of published posts and the cornerstones, in the module's tenant data (Infrastructure).
/// Changes are staged; <see cref="SaveAsync"/> writes them (the integration inbox saves them with the event it handles).
/// </summary>
public interface ILinkGraphStore
{
    Task<IndexedPost?> PostAsync(int postId, CancellationToken ct);

    Task<IReadOnlyList<IndexedPost>> PostsAsync(IReadOnlyCollection<int> postIds, CancellationToken ct);

    /// <summary>The posts with these ids (Content's, as text) or public ids.</summary>
    Task<IReadOnlyList<IndexedPost>> PostsByIdsAsync(IReadOnlyCollection<string> ids, CancellationToken ct);

    void Add(IndexedPost post);

    /// <summary>Replaces what is kept of a post's pages, concepts and links.</summary>
    Task ReplaceAsync(int postId, IReadOnlyList<IndexedPage> pages, IReadOnlyList<IndexedConcept> concepts, IReadOnlyList<PostLink> links,
        CancellationToken ct);

    /// <summary>Forgets a post: its row, pages, concepts and the links on its pages (links to it stay, marked by the caller).</summary>
    Task RemoveAsync(int postId, CancellationToken ct);

    /// <summary>The published post each of these paths is a page of.</summary>
    Task<IReadOnlyDictionary<string, int>> PostsByPathAsync(IReadOnlyCollection<string> paths, CancellationToken ct);

    /// <summary>Links (tracked, to change) on other posts' pages to one of these paths.</summary>
    Task<IReadOnlyList<PostLink>> LinksToPathsAsync(IReadOnlyCollection<string> paths, CancellationToken ct);

    /// <summary>Links (tracked, to change) to a post.</summary>
    Task<IReadOnlyList<PostLink>> LinksToPostAsync(int postId, CancellationToken ct);

    Task<IReadOnlyList<PostLink>> LinksFromAsync(int postId, CancellationToken ct);

    Task<IReadOnlyList<IndexedPage>> PagesAsync(IReadOnlyCollection<int> postIds, CancellationToken ct);

    Task<IReadOnlyList<IndexedConcept>> ConceptsAsync(IReadOnlyCollection<int> postIds, CancellationToken ct);

    /// <summary>The ids of published posts naming any of these concepts, newest first, at most <paramref name="take"/>.</summary>
    Task<IReadOnlyList<int>> PostsNamingAsync(IReadOnlyCollection<string> conceptIds, int take, CancellationToken ct);

    /// <summary>
    /// How many published posts name <paramref name="conceptId"/> and have a page in <paramref name="language"/> (or in a
    /// regional form of it, <c>ar-eg</c>, or a page without a language): the posts of its tag page, for thin tags (phase 3).
    /// </summary>
    Task<int> PostsNamingCountAsync(string conceptId, string language, CancellationToken ct);

    /// <summary>
    /// The concepts published posts name, the most named first, at most <paramref name="take"/>: the tag pages the
    /// sitemaps may list (wave 10b; thin ones are left out by <see cref="PostsNamingCountAsync"/>).
    /// </summary>
    Task<IReadOnlyList<string>> NamedConceptsAsync(int take, CancellationToken ct);

    /// <summary>
    /// The sections (primary categories) of published posts, the one with the most posts first, at most
    /// <paramref name="take"/>: the section pages the sitemaps may list (wave 10b).
    /// </summary>
    Task<IReadOnlyList<string>> SectionsAsync(int take, CancellationToken ct);

    /// <summary>The ids of published posts in a section (primary category), newest first, at most <paramref name="take"/> (wave 7b).</summary>
    Task<IReadOnlyList<int>> PostsInSectionAsync(string section, int take, CancellationToken ct);

    /// <summary>The ids of published posts with a page whose title contains <paramref name="text"/>, newest first, at most <paramref name="take"/>.</summary>
    Task<IReadOnlyList<int>> PostsTitledAsync(string text, int take, CancellationToken ct);

    /// <summary>
    /// The published posts no other post links to (no link of another post's page points at them), newest first: the
    /// page asked for and how many there are in all.
    /// </summary>
    Task<(IReadOnlyList<IndexedPost> Posts, int Total)> OrphansAsync(int skip, int take, CancellationToken ct);

    Task<Cornerstone?> CornerstoneAsync(int postId, CancellationToken ct);

    Task<IReadOnlyList<Cornerstone>> CornerstonesAsync(CancellationToken ct);

    void Add(Cornerstone cornerstone);

    void Remove(Cornerstone cornerstone);

    Task SaveAsync(CancellationToken ct);
}

/// <summary>A published post's page as Content renders it for readers.</summary>
/// <param name="Html">The whole HTML document.</param>
/// <param name="Culture">The page's language (Content's <c>Content-Language</c>).</param>
public sealed record PublishedPage(string Html, string? Culture);

/// <summary>
/// Content's published posts, as anyone reads them (<c>GET /api/content/public/{publicId}</c> and its <c>/render</c>),
/// with the tenant of the event being handled. Null: not found (taken down since). Throws when Content does not answer,
/// so the event is handled again later.
/// </summary>
public interface IPublishedPostSource
{
    Task<JsonElement?> PostAsync(string publicId, CancellationToken ct);

    Task<PublishedPage?> PageAsync(string publicId, string? culture, CancellationToken ct);
}
