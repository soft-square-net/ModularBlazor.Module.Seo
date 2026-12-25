using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// A post in one language, as readers of that language get it: its document with the translation applied (the language
/// and its parents, <c>ar-EG</c> then <c>ar</c>, as Content serves it), the original values beside it for the
/// translation rules, and its slug there.
/// </summary>
public sealed class PostLanguage
{
    /// <summary>The node id of the post itself in a translation overlay.</summary>
    public const string RootId = "$root";

    /// <summary>The language posts are written in when nothing names one (Content's fallback).</summary>
    public const string FallbackLanguage = "en";

    private PostLanguage(SourcePost post, string culture, string original, IReadOnlyList<SourceTranslation> chain)
    {
        Post = post;
        Culture = culture;
        OriginalLanguage = original;
        Chain = chain;
        Original = Build(post, []);
        Tree = Build(post, chain);
        TranslatedRootKeys = chain.SelectMany(t => t.Nodes?.GetValueOrDefault(RootId)?.Keys ?? []).ToHashSet(StringComparer.Ordinal);
    }

    public SourcePost Post { get; }

    /// <summary>The language of the page: the original language, or a translation's.</summary>
    public string Culture { get; }

    /// <summary>The language the post is written in (<see cref="OriginalOf"/>).</summary>
    public string OriginalLanguage { get; }

    public bool IsOriginal => string.Equals(Culture, OriginalLanguage, StringComparison.OrdinalIgnoreCase);

    /// <summary>The translations applied, least specific first.</summary>
    public IReadOnlyList<SourceTranslation> Chain { get; }

    /// <summary>The post in this language, as the renderer takes it.</summary>
    public RenderContent Tree { get; }

    /// <summary>The post in its original language.</summary>
    public RenderContent Original { get; }

    /// <summary>The root's values a translation of this language gives (empty in the original language).</summary>
    public IReadOnlySet<string> TranslatedRootKeys { get; }

    /// <summary>Whether the post's address ends with its slug (<see cref="SourcePost.AddressUsesSlug"/>).</summary>
    public bool AddressUsesSlug => Post.AddressUsesSlug;

    /// <summary>The slug of this language, when the post has one.</summary>
    public string? Slug => Post.Slugs is { } slugs
        ? slugs.FirstOrDefault(s => string.Equals(s.Key, Culture, StringComparison.OrdinalIgnoreCase)).Value
        : null;

    /// <summary>
    /// The post's original language: what Content says it is (<see cref="SourcePost.Language"/>, the one its page is in: a
    /// post may name none and still be in the tenant's default language), else, from a Content that does not say, its
    /// root's <c>inLanguage</c>, else <see cref="FallbackLanguage"/>.
    /// </summary>
    public static string OriginalOf(SourcePost post) =>
        post.Language?.Trim() is { Length: > 0 } said ? said
        : post.Document.Content.ValueKind == JsonValueKind.Object && post.Document.Content.TryGetProperty("inLanguage", out var v)
        && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } language
            ? language.Trim()
            : FallbackLanguage;

    /// <summary>Every language of the post: the original first, then each translation.</summary>
    public static IReadOnlyList<string> LanguagesOf(SourcePost post)
    {
        var original = OriginalOf(post);
        return [original, .. (post.Translations ?? []).Select(t => t.Language)
            .Where(l => !string.Equals(l, original, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The post in <paramref name="culture"/> (null: its original language), or null when it has no translation into
    /// that language: a language without a translation has no page (page-rules.md, "Translations").
    /// </summary>
    public static PostLanguage? Of(SourcePost post, string? culture)
    {
        var original = OriginalOf(post);
        var asked = string.IsNullOrWhiteSpace(culture) ? original : culture.Trim();
        var translations = post.Translations ?? [];
        var chain = new List<SourceTranslation>();
        // The language and its parents (ar-EG, ar), most specific last so it wins; the original language needs none.
        for (var tag = asked; tag.Length > 0; tag = tag.Contains('-') ? tag[..tag.LastIndexOf('-')] : "")
        {
            if (string.Equals(tag, original, StringComparison.OrdinalIgnoreCase)) break;
            if (translations.FirstOrDefault(t => string.Equals(t.Language, tag, StringComparison.OrdinalIgnoreCase)) is { } found)
                chain.Insert(0, found);
        }
        var isOriginal = string.Equals(asked, original, StringComparison.OrdinalIgnoreCase)
                         || asked.StartsWith(original + "-", StringComparison.OrdinalIgnoreCase);
        if (!isOriginal && chain.Count == 0) return null;
        return new PostLanguage(post, isOriginal && chain.Count == 0 ? original : asked, original, chain);
    }

    private static RenderContent Build(SourcePost post, IReadOnlyList<SourceTranslation> chain)
    {
        var d = post.Document;
        var root = Apply(WithPlainBody(d.Content, post.Body), RootId, chain);
        return new RenderContent(d.SchemaId, d.SchemaVersion, root, d.Style, [.. (d.Children ?? []).Select(n => Node(n, chain))], RootId);
    }

    private static RenderContent Node(SourceNode node, IReadOnlyList<SourceTranslation> chain) =>
        new(node.SchemaId, node.SchemaVersion, Apply(node.Content, node.NodeId, chain), node.Style,
            [.. (node.Children ?? []).Select(n => Node(n, chain))], node.NodeId);

    /// <summary>The post's plain body as the root's <c>body</c>, when the root holds none (posts written before bodies were values).</summary>
    private static JsonElement WithPlainBody(JsonElement content, string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || content.ValueKind != JsonValueKind.Object || content.TryGetProperty("body", out _)) return content;
        var values = JsonNode.Parse(content.GetRawText())!.AsObject();
        values["body"] = body;
        return JsonSerializer.SerializeToElement(values);
    }

    private static JsonElement Apply(JsonElement content, string nodeId, IReadOnlyList<SourceTranslation> chain)
    {
        if (chain.Count == 0 || content.ValueKind != JsonValueKind.Object) return content;
        JsonObject? values = null;
        foreach (var translation in chain)
            foreach (var (key, value) in translation.Nodes?.GetValueOrDefault(nodeId) ?? new Dictionary<string, SourceTranslatedValue>())
            {
                if (value?.Value.ValueKind is null or JsonValueKind.Undefined) continue;
                values ??= JsonNode.Parse(content.GetRawText())!.AsObject();
                values[key] = JsonNode.Parse(value.Value.GetRawText());
            }
        return values is null ? content : JsonSerializer.SerializeToElement(values);
    }
}
