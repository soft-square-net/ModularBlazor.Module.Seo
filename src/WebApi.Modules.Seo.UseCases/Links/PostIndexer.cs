using System.Text.Json;
using Microsoft.Extensions.Logging;
using soft.square.net.Content.Contracts;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Links;

/// <summary>
/// Keeps the link graph and the index of published posts from Content's events (operations.md, "The link graph"):
/// <list type="bullet">
/// <item><b>Published or updated</b>: reads the public post (its concepts and its <c>cornerstone</c> value) and renders
/// each of its languages' pages as readers get them (Content's public render, which runs the keyword-link hook), then
/// keeps the pages' addresses and titles, the post's concepts and every link of its pages, pointing internal links at the
/// posts they reach. Links other posts already had to its addresses now point at it. Its <c>cornerstone</c> value marks
/// or unmarks it.</item>
/// <item><b>Taken down</b>: forgets its pages, concepts and links; links to it are marked <see cref="PostLink.Gone"/>.</item>
/// </list>
/// An event older than what is kept is dropped (Content's versions only grow). Changes are staged; the inbox saves them
/// with the event.
/// </summary>
public sealed class PostIndexer(IPublishedPostSource content, ILinkGraphStore store, PolicyReader policies, TimeProvider clock,
    ILoggerFactory loggers)
{
    /// <summary>The post's own SEO value marking it a cornerstone.</summary>
    public const string CornerstoneKey = "cornerstone";

    /// <summary>The most concepts kept per post (Content carries at most 50).</summary>
    public const int MaxConcepts = 50;

    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Seo.Links");

    public async Task IndexAsync(PostPublication published, CancellationToken ct)
    {
        if (published.PostId <= 0 || string.IsNullOrWhiteSpace(published.PublicId)) return;
        var kept = await store.PostAsync(published.PostId, ct);
        if (kept is not null && !kept.Accepts(published.Version)) return;

        if (await content.PostAsync(published.PublicId, ct) is not { } post)
        {
            _log.LogInformation("Post {Post} was taken down before its pages were read; nothing is indexed", published.PostId);
            return;
        }
        var values = Property(Property(post, "document"), "content");
        var now = clock.GetUtcNow();
        var hosts = await SiteHostsAsync(ct);

        // Concepts: as the public post carries them; when Keywords did not answer (null) the kept ones stay.
        IReadOnlyList<IndexedConcept>? concepts = null;
        if (Property(post, "concepts") is { ValueKind: JsonValueKind.Array } list)
            concepts = [.. list.Deserialize<List<PostConcept>>(Json)!.Where(c => !string.IsNullOrWhiteSpace(c.Id)).Take(MaxConcepts)
                .Select(c => new IndexedConcept(published.PostId, c.Id, c.From?.FirstOrDefault()))];
        concepts ??= [.. (await store.ConceptsAsync([published.PostId], ct)).Select(c => new IndexedConcept(published.PostId, c.ConceptId, c.From))];

        var pages = new List<IndexedPage>();
        var links = new List<(string Culture, PageLink Link)>();
        foreach (var culture in Cultures(published, post))
        {
            if (await content.PageAsync(published.PublicId, culture, ct) is not { } page) continue;
            var pageCulture = (page.Culture ?? culture ?? "").Trim().ToLowerInvariant();
            if (pages.Any(p => p.Culture == pageCulture)) continue; // a language Content serves in another's place
            var address = AddressOf(published, pageCulture);
            var path = LinkPaths.Normalize(address);
            if (path is null || path.Length > IndexedPage.PathMaxLength) continue;
            pages.Add(new IndexedPage(published.PostId, pageCulture, path, PageLinks.Title(page.Html) ?? published.Title));
            links.AddRange(PageLinks.Read(page.Html, hosts, path).Select(l => (pageCulture, l)));
        }

        var targets = await store.PostsByPathAsync([.. links.Select(l => l.Link.Path).OfType<string>().Distinct(StringComparer.Ordinal)], ct);
        var rows = links.Select(l =>
        {
            var row = new PostLink(published.PostId, l.Culture, l.Link.Href, l.Link.Path, l.Link.Anchor, l.Link.Keyword, l.Link.ConceptId, l.Link.Rel, now);
            if (l.Link.Path is { } p && targets.TryGetValue(p, out var target) && target != published.PostId) row.PointTo(target);
            return row;
        }).ToList();

        var cornerstoneValue = values is { } v && Property(v, CornerstoneKey) is { ValueKind: JsonValueKind.True };
        if (kept is null)
        {
            kept = new IndexedPost(published.PostId, published.PublicId);
            store.Add(kept);
        }
        kept.Update(published.Version, published.PostKind, published.Title, published.PrimaryCategoryId, published.PublishedAt,
            published.UpdatedAt, cornerstoneValue, now);
        await store.ReplaceAsync(published.PostId, pages, concepts, rows, ct);

        // Links other posts had to these addresses (published before this post, or to an older address of it) reach it now.
        foreach (var link in await store.LinksToPathsAsync([.. pages.Select(p => p.Path)], ct))
            if (link.PostId != published.PostId) link.PointTo(published.PostId);

        await SyncCornerstoneAsync(published.PostId, cornerstoneValue, published.By, now, ct);
        _log.LogDebug("Indexed post {Post} v{Version}: {Pages} pages, {Links} links, {Concepts} concepts",
            published.PostId, published.Version, pages.Count, rows.Count, concepts.Count);
    }

    public async Task RemoveAsync(PostUnpublished removed, CancellationToken ct)
    {
        if (removed.PostId <= 0) return;
        var kept = await store.PostAsync(removed.PostId, ct);
        if (kept is not null && removed.Version < kept.Version) return;
        var now = clock.GetUtcNow();
        foreach (var link in await store.LinksToPostAsync(removed.PostId, ct)) link.TargetGone(now);
        await store.RemoveAsync(removed.PostId, ct);
        if (await store.CornerstoneAsync(removed.PostId, ct) is { Source: Cornerstone.FromPost } marked) store.Remove(marked);
    }

    private async Task SyncCornerstoneAsync(int postId, bool value, string? by, DateTimeOffset now, CancellationToken ct)
    {
        var marked = await store.CornerstoneAsync(postId, ct);
        if (value && marked is null)
            store.Add(new Cornerstone(postId, Cornerstone.FromPost, string.IsNullOrWhiteSpace(by) ? "content" : by, now));
        else if (!value && marked is { Source: Cornerstone.FromPost })
            store.Remove(marked);
    }

    /// <summary>The site's hosts (the profiles' primary hosts): links to them are internal.</summary>
    private async Task<IReadOnlyCollection<string>> SiteHostsAsync(CancellationToken ct)
    {
        var policy = await policies.CurrentAsync(ct);
        return [.. policy.Policy.Profiles.Values.Select(p => p.PrimaryHost).OfType<string>().Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The languages to read: every address's, the translations, and the public post's served languages, then always the
    /// post's own page (no language: Content's default), since Content names only the translations in <c>languages</c> and
    /// leaves <c>servedLanguages</c> empty for a document in its own language. A page Content serves in a language already
    /// read is skipped by its <c>Content-Language</c>.
    /// </summary>
    public static IReadOnlyList<string?> Cultures(PostPublication published, JsonElement post)
    {
        var cultures = new List<string>();
        void Add(string? c)
        {
            if (!string.IsNullOrWhiteSpace(c) && !cultures.Contains(c.Trim(), StringComparer.OrdinalIgnoreCase)) cultures.Add(c.Trim());
        }
        foreach (var a in published.Addresses ?? []) Add(a.Culture);
        foreach (var l in published.Languages ?? []) Add(l);
        foreach (var l in KeywordLinkRequests.Strings(Property(post, "servedLanguages"))) Add(l);
        foreach (var l in KeywordLinkRequests.Strings(Property(post, "languages"))) Add(l);
        return [.. cultures, null];
    }

    /// <summary>The page's address in a language: its address there, else the post's address without a language, its permalink, its public path.</summary>
    public static string AddressOf(PostPublication published, string culture)
    {
        var addresses = published.Addresses ?? [];
        return addresses.FirstOrDefault(a => string.Equals(a.Culture, culture, StringComparison.OrdinalIgnoreCase))?.Path
               ?? addresses.FirstOrDefault(a => a.Culture is null || a.Culture.Split('-')[0].Equals(culture.Split('-')[0], StringComparison.OrdinalIgnoreCase))?.Path
               ?? published.Permalink
               ?? published.PublicPath;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static JsonElement? Property(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty(name, out var v) ? v : null;
}

/// <summary>Content's publication events, handed to <see cref="PostIndexer"/> (the manifest's subscriptions, <see cref="SeoEvents.Subscriptions"/>).</summary>
public sealed class PostIndexHandler(PostIndexer indexer) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Data.ValueKind != JsonValueKind.Object) return;
        switch (envelope.Type)
        {
            case ContentEventTypes.PostPublished or ContentEventTypes.PostUpdated:
                await indexer.IndexAsync(envelope.DataAs<PostPublication>(), ct);
                break;
            case ContentEventTypes.PostUnpublished:
                await indexer.RemoveAsync(envelope.DataAs<PostUnpublished>(), ct);
                break;
        }
    }
}
