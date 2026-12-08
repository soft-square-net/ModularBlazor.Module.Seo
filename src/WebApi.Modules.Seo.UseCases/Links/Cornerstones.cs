using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Links;

/// <summary>A cornerstone post: who marked it and how, and what the index knows of it (null while it is not published).</summary>
/// <param name="PostId">Content's id of the post.</param>
/// <param name="Source"><c>editor</c> (marked here) or <c>post</c> (its <c>cornerstone</c> value).</param>
/// <param name="Published">Whether the post is published now (it is in the index).</param>
/// <param name="Concepts">The concepts it is the cornerstone for: the ones it names.</param>
public sealed record CornerstoneDto(
    int PostId,
    string Source,
    string MarkedBy,
    DateTimeOffset MarkedAt,
    string? Note,
    bool Published,
    string? PublicId,
    string? Title,
    string? Path,
    IReadOnlyList<string> Concepts);

/// <summary><c>GET /cornerstones?concept=</c>: the tenant's cornerstone posts, those for one concept when it is named.</summary>
public sealed record ListCornerstonesQuery(string? Concept) : IQuery<Result<IReadOnlyList<CornerstoneDto>>>;

/// <summary><c>PUT /cornerstones/{postId}</c>: marks a published post as a cornerstone (needs <c>seo.cornerstones</c>).</summary>
public sealed record MarkCornerstoneCommand(int PostId, string? Note) : ICommand<Result<CornerstoneDto>>;

/// <summary><c>DELETE /cornerstones/{postId}</c>: unmarks it (needs <c>seo.cornerstones</c>).</summary>
public sealed record UnmarkCornerstoneCommand(int PostId) : ICommand<Result>;

public sealed class CornerstoneHandlers(ILinkGraphStore store, IAccessScopes access, TimeProvider clock) :
    IQueryHandler<ListCornerstonesQuery, Result<IReadOnlyList<CornerstoneDto>>>,
    ICommandHandler<MarkCornerstoneCommand, Result<CornerstoneDto>>,
    ICommandHandler<UnmarkCornerstoneCommand, Result>
{
    public async ValueTask<Result<IReadOnlyList<CornerstoneDto>>> Handle(ListCornerstonesQuery query, CancellationToken ct)
    {
        var marked = await store.CornerstonesAsync(ct);
        if (marked.Count == 0) return Result<IReadOnlyList<CornerstoneDto>>.Success([]);
        var ids = marked.Select(c => c.PostId).ToList();
        var dtos = await DtosAsync(marked, ids, ct);
        if (query.Concept is { Length: > 0 } concept)
            dtos = [.. dtos.Where(d => d.Concepts.Contains(concept.Trim(), StringComparer.Ordinal))];
        return Result<IReadOnlyList<CornerstoneDto>>.Success(dtos);
    }

    public async ValueTask<Result<CornerstoneDto>> Handle(MarkCornerstoneCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<CornerstoneDto>.Unauthorized(Texts.T("Sign in first."));
        if (command.Note is { Length: > Cornerstone.NoteMaxLength })
            return Result<CornerstoneDto>.Invalid(new ValidationError("note", Texts.T("The note is at most {0} characters.", Cornerstone.NoteMaxLength)));
        if (await store.PostAsync(command.PostId, ct) is null)
            return Result<CornerstoneDto>.NotFound(Texts.T("Post {0} is not published; only published posts can be cornerstones (or set its Cornerstone value before publishing).", command.PostId));

        var now = clock.GetUtcNow();
        var marked = await store.CornerstoneAsync(command.PostId, ct);
        if (marked is null)
        {
            marked = new Cornerstone(command.PostId, Cornerstone.FromEditor, me, now, command.Note);
            store.Add(marked);
        }
        else marked.MarkByEditor(me, now, command.Note);
        await store.SaveAsync(ct);
        return (await DtosAsync([marked], [command.PostId], ct))[0];
    }

    public async ValueTask<Result> Handle(UnmarkCornerstoneCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result.Unauthorized(Texts.T("Sign in first."));
        if (await store.CornerstoneAsync(command.PostId, ct) is not { } marked)
            return Result.NotFound(Texts.T("Post {0} is not a cornerstone.", command.PostId));
        store.Remove(marked);
        await store.SaveAsync(ct);
        return Result.Success();
    }

    private async Task<List<CornerstoneDto>> DtosAsync(IReadOnlyList<Cornerstone> marked, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var posts = (await store.PostsAsync(ids, ct)).ToDictionary(p => p.PostId);
        var pages = (await store.PagesAsync(ids, ct)).ToLookup(p => p.PostId);
        var concepts = (await store.ConceptsAsync(ids, ct)).ToLookup(c => c.PostId);
        return [.. marked.Select(c =>
        {
            var post = posts.GetValueOrDefault(c.PostId);
            return new CornerstoneDto(c.PostId, c.Source, c.MarkedBy, c.MarkedAt, c.Note, post is not null, post?.PublicId, post?.Title,
                pages[c.PostId].FirstOrDefault()?.Path, [.. concepts[c.PostId].Select(x => x.ConceptId).Distinct(StringComparer.Ordinal)]);
        }).OrderByDescending(d => d.MarkedAt)];
    }
}

/// <summary>A link of the graph, as the API shows it.</summary>
public sealed record PostLinkDto(
    int PostId,
    string Culture,
    string Href,
    string? Path,
    bool Internal,
    int? TargetPostId,
    string Anchor,
    bool Keyword,
    string? ConceptId,
    string? Rel,
    DateTimeOffset FoundAt,
    string? Status)
{
    public static PostLinkDto From(PostLink l) =>
        new(l.PostId, l.Culture, l.Href, l.Path, l.Internal, l.TargetPostId, l.Anchor, l.Keyword, l.ConceptId, l.Rel, l.FoundAt, l.Status);
}

/// <summary>What the link graph knows of a post: whether it is indexed, the links on its pages, and the links to it from other posts.</summary>
public sealed record PostLinksDto(int PostId, bool Published, int? Version, DateTimeOffset? IndexedAt, bool Cornerstone,
    IReadOnlyList<PostLinkDto> Outgoing, IReadOnlyList<PostLinkDto> Incoming);

/// <summary><c>GET /links/{postId}</c>: the post's links, both ways.</summary>
public sealed record GetPostLinksQuery(int PostId) : IQuery<Result<PostLinksDto>>;

public sealed class GetPostLinksHandler(ILinkGraphStore store) : IQueryHandler<GetPostLinksQuery, Result<PostLinksDto>>
{
    public async ValueTask<Result<PostLinksDto>> Handle(GetPostLinksQuery query, CancellationToken ct)
    {
        if (query.PostId <= 0) return Result<PostLinksDto>.Invalid(new ValidationError("postId", Texts.T("Name the post (its id).")));
        var post = await store.PostAsync(query.PostId, ct);
        var outgoing = await store.LinksFromAsync(query.PostId, ct);
        var incoming = await store.LinksToPostAsync(query.PostId, ct);
        var cornerstone = await store.CornerstoneAsync(query.PostId, ct) is not null;
        return new PostLinksDto(query.PostId, post is not null, post?.Version, post?.IndexedAt, cornerstone,
            [.. outgoing.Select(PostLinkDto.From)], [.. incoming.Select(PostLinkDto.From)]);
    }
}
