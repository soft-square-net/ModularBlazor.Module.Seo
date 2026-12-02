using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Host;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// A post as Content serves it to someone who may read it (<c>GET /api/content/posts/{id}</c>): the working copy, which
/// is what is about to be published. Module.Seo keeps no post data; it reads this each time it checks.
/// </summary>
/// <param name="Id">Content's id of the post.</param>
/// <param name="PostKind">The post's kind, a DynamicFields root field key (<c>post.news</c>).</param>
/// <param name="Version">The post's current version.</param>
/// <param name="Body">The plain body of a post written before bodies were values (the root's <c>body</c> when it has none).</param>
/// <param name="Document">The post's values and blocks.</param>
/// <param name="Translations">Its translations, one overlay per language.</param>
/// <param name="Slugs">Its slug per language.</param>
public sealed record SourcePost(
    int Id,
    string PostKind,
    int Version,
    string? Body,
    SourceDocument Document,
    IReadOnlyList<SourceTranslation>? Translations,
    IReadOnlyDictionary<string, string>? Slugs);

/// <summary>A post's document: the root field (its schema id and version), values, style and blocks.</summary>
public sealed record SourceDocument(string SchemaId, int SchemaVersion, JsonElement Content, JsonElement Style, IReadOnlyList<SourceNode>? Children)
{
    /// <summary>The schema of a post made from a title and body alone, which has no DynamicFields field to render with.</summary>
    public const string LegacySchemaId = "legacy.basic";
}

/// <summary>One block or nested content of a post.</summary>
public sealed record SourceNode(string NodeId, string SchemaId, int SchemaVersion, JsonElement Content, JsonElement Style, IReadOnlyList<SourceNode>? Children);

/// <summary>
/// A post's text in one more language: per node id (<c>$root</c> for the post itself), per value key, the translated value.
/// Everything else (shape, ids, images, numbers) is the document's own.
/// </summary>
public sealed record SourceTranslation(string Language, IReadOnlyDictionary<string, IReadOnlyDictionary<string, SourceTranslatedValue>>? Nodes);

/// <summary>One translated value (a string, or a list of strings).</summary>
public sealed record SourceTranslatedValue(JsonElement Value);

/// <summary>Why a post could not be read.</summary>
public enum PostReadStatus
{
    Found,
    /// <summary>No such post, or the caller may not read it (Content answers the same for both).</summary>
    NotFound,
    /// <summary>Content did not answer.</summary>
    Unavailable
}

/// <summary>Reads a post from Content, as the caller (Infrastructure, through the gateway).</summary>
public interface IPostSource
{
    Task<(PostReadStatus Status, SourcePost? Post)> GetAsync(string postId, CancellationToken ct);
}

/// <summary>
/// Storage's information on the images a post names (widths, renditions, the alternative text Storage keeps), by file
/// id. Files that are not images, or that Storage does not answer for, are left out.
/// </summary>
public interface IImageSource
{
    Task<IReadOnlyDictionary<string, RenderImage>> ImagesAsync(IReadOnlyCollection<string> fileIds, CancellationToken ct);

    /// <summary>The public origin Storage's relative paths are under (the gateway's), for the rendered page.</summary>
    string? AssetOrigin { get; }
}
