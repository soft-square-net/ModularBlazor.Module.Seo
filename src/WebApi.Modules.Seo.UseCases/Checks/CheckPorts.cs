using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.Seo.Linking.Rendering;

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
/// <param name="UrlPattern">
/// Its kind's URL pattern (Content's <c>urlPattern</c>: <c>{urlPrefix}/{slug}</c>, or dated news's
/// <c>{urlPrefix}/{year}/{month}/{day}/{publicId}</c>); null from a Content without patterns, whose addresses all end
/// with the slug.
/// </param>
/// <param name="PrimaryCategoryId">Its section (Content's primary category), for the "section" keyword suggestions.</param>
/// <param name="Language">
/// The language it is written in, as Content works it out (the document's, else the address's, else the tenant's default);
/// null from a Content that does not say.
/// </param>
/// <param name="Actions">What the caller may do with it now (Content's <c>actions</c>); null from a Content that does not say.</param>
public sealed record SourcePost(
    int Id,
    string PostKind,
    int Version,
    string? Body,
    SourceDocument Document,
    IReadOnlyList<SourceTranslation>? Translations,
    IReadOnlyDictionary<string, string>? Slugs,
    string? UrlPattern = null,
    string? PrimaryCategoryId = null,
    SourceActions? Actions = null,
    string? Language = null)
{
    /// <summary>The caller may change the post's values or its translations (dismissing a suggestion on it needs as much).</summary>
    public bool CallerMayEdit => Actions is null || Actions.EditValues || Actions.Translate;

    /// <summary>
    /// Whether the post's address ends with its slug. A kind whose pattern ends with the public id (dated news) has no slug
    /// in its address, so the slug rules have nothing to say about it.
    /// </summary>
    public bool AddressUsesSlug =>
        UrlPattern is not { Length: > 0 } pattern || pattern.Trim().TrimEnd('/').EndsWith("{slug}", StringComparison.Ordinal);
}

/// <summary>What the caller may do with a post now (the part of Content's <c>actions</c> Module.Seo reads).</summary>
public sealed record SourceActions(bool EditValues, bool Translate);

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
/// Keywords' concepts by id, as the caller may read them (<c>GET /api/keywords/concepts/{id}</c>): slug, names per
/// language (hidden labels left out), <c>sameAs</c>; retired and unknown concepts left out. Null when Keywords can not be
/// asked (not installed, refused, down): the check then renders without keyword links and says so.
/// </summary>
public interface IConceptSource
{
    Task<IReadOnlyList<PostConcept>?> ConceptsAsync(IReadOnlyCollection<string> ids, CancellationToken ct);
}

/// <summary>A schema.org property a post lacks for its kind's rich result, and the root value that would carry it.</summary>
public sealed record RichResultGap(string Property, bool Required, string? ValueKey, string? ValueLabel);

/// <summary>
/// DynamicFields' answer on a post's rich result: the Google feature (<c>Recipe</c>; null: the kind earns none) and what
/// the post's JSON-LD lacks for it.
/// </summary>
public sealed record RichResultCheck(string? Feature, IReadOnlyList<RichResultGap> Missing);

/// <summary>
/// Asks DynamicFields what a post lacks for its kind's rich result (<c>POST /api/dynamicfields/content/rich-result</c>,
/// as the caller). DynamicFields owns the requirements, so this module keeps no copy. Null when it can not be asked
/// (refused, down, or a version of DynamicFields without it): the rule is then listed as not checked.
/// </summary>
public interface IRichResultSource
{
    Task<RichResultCheck?> CheckAsync(RenderContent post, CancellationToken ct);
}

/// <summary>
/// One head value as DynamicFields resolves it (W9 P2): the text or image id, where it came from (<c>Post</c>: the post's own
/// value; <c>Default</c>: the kind's template; <c>Fallback</c>: the headline, the description, the lead image; <c>None</c>),
/// the post value that sets it, and for a default the template.
/// </summary>
public sealed record ResolvedSeoValue(string? Value, string Source, string Property, string? Template = null)
{
    public const string Post = "Post";
    public const string Default = "Default";

    /// <summary>The value is the post kind's default, filled in with the post's tokens.</summary>
    public bool IsDefault => Source == Default && Value is not null;
}

/// <summary>
/// A post's head values resolved with its kind's search and sharing defaults: the post's own value always wins, then the
/// kind's default, then the old fallback. <see cref="UnknownTokens"/>: tokens the templates use that DynamicFields does
/// not know (they render as nothing).
/// </summary>
public sealed record ResolvedSeoCheck(ResolvedSeoValue Title, ResolvedSeoValue Description, ResolvedSeoValue ShareTitle,
    ResolvedSeoValue ShareDescription, ResolvedSeoValue Image, IReadOnlyList<string>? UnknownTokens = null);

/// <summary>
/// Asks DynamicFields for a post's head values resolved with its kind's search and sharing defaults
/// (<c>POST /api/dynamicfields/content/seo-defaults</c>, as the caller). DynamicFields owns the defaults and the tokens, so
/// this module keeps no copy. Null when it can not be asked (refused, down, or a version of DynamicFields without it):
/// the rules then read the post's own values, as before the defaults.
/// </summary>
public interface ISeoDefaultsSource
{
    Task<ResolvedSeoCheck?> ResolveAsync(RenderContent post, string culture, string? siteName, CancellationToken ct);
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
