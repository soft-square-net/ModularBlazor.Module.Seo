using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// A post as the SEO panel needs it, read from Content's <c>GET /api/content/posts/{id}</c> (the working copy the
/// caller may see): its version and kind, its root values and their translations, its slugs and what the caller may do.
/// It builds the two requests the panel saves with: <c>PUT /api/content/posts/{id}</c> for the original language and
/// <c>PUT /api/content/posts/{id}/translations/{language}</c> for a translation. Content checks the version on both, so a
/// save over someone else's newer version is refused (409), never lost.
/// </summary>
public sealed class PanelPost
{
    /// <summary>The node id of the post itself in a translation overlay (Content's and DynamicFields').</summary>
    public const string RootId = "$root";

    /// <summary>The language posts are written in when nothing names one (Content's fallback).</summary>
    public const string FallbackLanguage = "en";

    private readonly JsonObject _post;

    private PanelPost(JsonObject post)
    {
        _post = post;
        Id = post["id"]?.GetValue<int>() ?? 0;
        Version = post["version"]?.GetValue<int>() ?? 0;
        Kind = Str(post["postKind"]) ?? "";
        Title = Str(post["title"]) ?? "";
        Body = Str(post["body"]);
        Document = post["document"] as JsonObject ?? new JsonObject();
        Root = Document["content"] as JsonObject ?? new JsonObject();
        OriginalLanguage = Str(post["language"])?.Trim() is { Length: > 0 } said ? said
            : Str(Root["inLanguage"])?.Trim() is { Length: > 0 } language ? language : FallbackLanguage;
        foreach (var t in post["translations"] as JsonArray ?? [])
            if (t is JsonObject translation && Str(translation["language"]) is { Length: > 0 } tag)
                Translations[tag] = translation["nodes"] as JsonObject ?? new JsonObject();
        foreach (var (culture, slug) in post["slugs"] as JsonObject ?? new JsonObject())
            if (Str(slug) is { Length: > 0 } value) Slugs[culture] = value;
        UrlPrefix = Str(post["urlPrefix"]);
        CanonicalPath = Str(post["canonicalPath"]);
        UrlPattern = Str(post["urlPattern"]);
        foreach (var (culture, path) in post["plannedPaths"] as JsonObject ?? new JsonObject())
            if (Str(path) is { Length: > 0 } value) PlannedPaths[culture] = value;
        var actions = post["actions"] as JsonObject;
        CanEditValues = actions?["editValues"]?.GetValue<bool>() ?? false;
        CanTranslate = actions?["translate"]?.GetValue<bool>() ?? false;
    }

    public int Id { get; }
    public int Version { get; }

    /// <summary>The post kind: a DynamicFields root post field key (<c>post.news</c>).</summary>
    public string Kind { get; }
    public string Title { get; }
    public string? Body { get; }

    /// <summary>The working document (<c>schemaId</c>, <c>content</c>, <c>style</c>, <c>children</c>).</summary>
    public JsonObject Document { get; }

    /// <summary>The DynamicFields field the root is made with (the document's <c>schemaId</c>).</summary>
    public string? SchemaId => Str(Document["schemaId"]);

    /// <summary>The published version of that field (the document's <c>schemaVersion</c>).</summary>
    public int SchemaVersion => Document["schemaVersion"] is JsonValue v && v.TryGetValue<int>(out var version) ? version : 0;

    /// <summary>The root's values in the original language.</summary>
    public JsonObject Root { get; }

    /// <summary>
    /// The language the post is written in, as Content says (<c>language</c>); from a Content that does not say, the root's
    /// <c>inLanguage</c>, else <see cref="FallbackLanguage"/>.
    /// </summary>
    public string OriginalLanguage { get; }

    /// <summary>Each translation's overlay (node id → key → <c>{ value, sourceHash }</c>), by language.</summary>
    public Dictionary<string, JsonObject> Translations { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Slugs { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? UrlPrefix { get; }

    /// <summary>The live version's public path, once published.</summary>
    public string? CanonicalPath { get; }

    /// <summary>
    /// The kind's URL pattern (Content's <c>urlPattern</c>, such as dated news's <c>{urlPrefix}/{year}/{month}/{day}/{publicId}</c>);
    /// null from a Content without patterns.
    /// </summary>
    public string? UrlPattern { get; }

    /// <summary>
    /// The paths a publication now would give the post (Content's <c>plannedPaths</c>): by culture, or <c>und</c> for the
    /// one path of every language. Empty from a Content without patterns.
    /// </summary>
    public Dictionary<string, string> PlannedPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The path a publication now would give the post in <paramref name="culture"/> (or its parents), else its one path for
    /// every language; null when Content did not say.
    /// </summary>
    public string? PlannedPath(string? culture)
    {
        for (var c = culture; !string.IsNullOrEmpty(c); c = c.LastIndexOf('-') is var dash and > 0 ? c[..dash] : null)
            if (PlannedPaths.TryGetValue(c, out var path)) return path;
        return PlannedPaths.TryGetValue("und", out var shared) ? shared : null;
    }

    /// <summary>The caller may edit the post's values now (Content's <c>actions.editValues</c>).</summary>
    public bool CanEditValues { get; }

    /// <summary>The caller may change its translations (Content's <c>actions.translate</c>).</summary>
    public bool CanTranslate { get; }

    /// <summary>Every language of the post: the original first, then each translation.</summary>
    public IReadOnlyList<string> Languages =>
        [OriginalLanguage, .. Translations.Keys.Where(l => !string.Equals(l, OriginalLanguage, StringComparison.OrdinalIgnoreCase))];

    public static PanelPost Parse(string json) =>
        new(JsonNode.Parse(json) as JsonObject ?? throw new JsonException("The post is not a JSON object."));

    public static PanelPost From(JsonObject post) => new(post);

    /// <summary>
    /// The post in <paramref name="culture"/> (null: the original language), as readers of it get the root's values:
    /// the original, with the translations of the language and its parents laid over it (<c>ar</c>, then <c>ar-EG</c>).
    /// Null when the post has no translation into that language (it has no page there).
    /// </summary>
    public PostInLanguage? In(string? culture)
    {
        var asked = string.IsNullOrWhiteSpace(culture) ? OriginalLanguage : culture.Trim();
        var chain = new List<string>();
        for (var tag = asked; tag.Length > 0; tag = tag.Contains('-') ? tag[..tag.LastIndexOf('-')] : "")
        {
            if (string.Equals(tag, OriginalLanguage, StringComparison.OrdinalIgnoreCase)) break;
            if (Translations.Keys.FirstOrDefault(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)) is { } found)
                chain.Insert(0, found);
        }
        var isOriginal = string.Equals(asked, OriginalLanguage, StringComparison.OrdinalIgnoreCase)
                         || asked.StartsWith(OriginalLanguage + "-", StringComparison.OrdinalIgnoreCase);
        if (!isOriginal && chain.Count == 0) return null;
        return new PostInLanguage(this, isOriginal && chain.Count == 0 ? OriginalLanguage : asked, chain);
    }

    /// <summary>The body of <c>PUT /api/content/posts/{id}</c>: the document with the form's values on its root.</summary>
    public JsonObject EditRequest(SeoForm form)
    {
        var document = (JsonObject)Document.DeepClone();
        var root = document["content"] as JsonObject ?? new JsonObject();
        document["content"] = root;
        Apply(root, form);
        return new JsonObject
        {
            ["version"] = Version,
            ["title"] = Title,
            ["body"] = Body ?? "",
            ["document"] = document
        };
    }

    /// <summary>The root's values in the original language as a save of <paramref name="form"/> would leave them.</summary>
    internal JsonObject RootWith(SeoForm form)
    {
        var root = (JsonObject)Root.DeepClone();
        Apply(root, form);
        return root;
    }

    private static void Apply(JsonObject root, SeoForm form)
    {
        foreach (var key in SeoKeys.Texts.Where(form.Changed))
            SetText(root, key, form.Text(key));
        foreach (var key in SeoKeys.Images.Where(form.Changed))
            SetImage(root, key, form.Image(key));
        if (form.Changed(SeoKeys.Canonical)) SetText(root, SeoKeys.Canonical, form.Canonical);
        if (form.Changed(SeoKeys.Noindex)) root[SeoKeys.Noindex] = form.Noindex;
    }

    /// <summary>
    /// The body of <c>PUT /api/content/posts/{id}</c> that adds a suggested concept to one of the post's Keyword values
    /// (wave 7b, "Add" in the suggestions): the value keeps what it names, and gets the concept's id after them (a value
    /// holding one concept gets it in place of the one it had).
    /// </summary>
    public JsonObject AddConceptRequest(string key, string conceptId, bool multiple)
    {
        var document = (JsonObject)Document.DeepClone();
        var root = document["content"] as JsonObject ?? new JsonObject();
        document["content"] = root;
        root[key] = WithConcept(root[key], conceptId, multiple);
        return new JsonObject
        {
            ["version"] = Version,
            ["title"] = Title,
            ["body"] = Body ?? "",
            ["document"] = document
        };
    }

    /// <summary>A Keyword value with one more concept (ids are kept as they were written: text or numbers).</summary>
    public static JsonNode WithConcept(JsonNode? value, string conceptId, bool multiple)
    {
        if (!multiple) return JsonValue.Create(conceptId);
        var items = value switch
        {
            JsonArray array => array.Where(i => i is not null).Select(i => i!.DeepClone()).ToList(),
            JsonValue single when single.ToString() is { Length: > 0 } => [single.DeepClone()],
            _ => new List<JsonNode>()
        };
        if (!items.Any(i => string.Equals(i.ToString(), conceptId, StringComparison.Ordinal))) items.Add(JsonValue.Create(conceptId));
        return new JsonArray([.. items]);
    }

    /// <summary>
    /// The body of <c>PUT /api/content/posts/{id}/translations/{language}</c>: the language's whole overlay as it is, with
    /// the form's texts on the root. Each translated text carries the hash of the original value it translates (as
    /// DynamicFields' translate dialog writes it), so the translation is current; an empty text is left out, and readers
    /// get the original's.
    /// </summary>
    public JsonObject TranslationRequest(string language, SeoForm form)
    {
        var nodes = Translations.TryGetValue(language, out var existing) ? (JsonObject)existing.DeepClone() : new JsonObject();
        var root = nodes[RootId] as JsonObject ?? new JsonObject();
        nodes[RootId] = root;
        foreach (var key in SeoKeys.Texts.Where(form.Changed))
        {
            var text = form.Text(key);
            if (string.IsNullOrWhiteSpace(text)) root.Remove(key);
            else root[key] = new JsonObject { ["value"] = text.Trim(), ["sourceHash"] = SourceHash(Root[key]) };
        }
        if (root.Count == 0) nodes.Remove(RootId);
        return new JsonObject { ["version"] = Version, ["nodes"] = nodes };
    }

    /// <summary>
    /// DynamicFields' hash of a source value (<c>ContentTranslator.SourceHash</c>): 16 hex digits of SHA-256 over
    /// <c>"s:" + text</c> for a text, <c>"j:" + JSON</c> otherwise. A value that is not there hashes as an empty text.
    /// </summary>
    public static string SourceHash(JsonNode? value)
    {
        var canonical = value switch
        {
            null => "s:",
            JsonValue v when v.TryGetValue<string>(out var text) => "s:" + text,
            _ => "j:" + value.ToJsonString()
        };
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..16];
    }

    private static void SetText(JsonObject root, string key, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) root.Remove(key);
        else root[key] = text.Trim();
    }

    private static void SetImage(JsonObject root, string key, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) root.Remove(key);
        else if (IdOf(root[key]) != id) root[key] = id; // an unchanged value keeps its shape (an object with its id)
    }

    internal static string? Str(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>A text value (a list of texts is joined), or null when empty.</summary>
    internal static string? TextOf(JsonNode? node)
    {
        var text = node switch
        {
            JsonValue v when v.TryGetValue<string>(out var s) => s,
            JsonArray a => string.Join(' ', a.OfType<JsonValue>().Select(Str).Where(s => s is not null)),
            _ => null
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>The id an asset value names: a text, an object with its <c>id</c>, or the first of a list.</summary>
    internal static string? IdOf(JsonNode? node)
    {
        var item = node is JsonArray list ? list.FirstOrDefault() : node;
        return item switch
        {
            JsonValue v when v.TryGetValue<string>(out var id) && id.Length > 0 => id,
            JsonObject o => Str(o["id"]) is { Length: > 0 } id ? id : null,
            _ => null
        };
    }
}

/// <summary>A post's root values in one language: the original with that language's translations laid over it.</summary>
public sealed class PostInLanguage(PanelPost post, string culture, IReadOnlyList<string> chain)
{
    public PanelPost Post { get; } = post;

    /// <summary>The language of the page.</summary>
    public string Culture { get; } = culture;

    /// <summary>The translations laid over the original, least specific first; empty in the original language.</summary>
    public IReadOnlyList<string> Chain { get; } = chain;

    public bool IsOriginal => Chain.Count == 0;

    /// <summary>The translation a save in this language writes to: the most specific one there is.</summary>
    public string? TranslationLanguage => Chain.Count == 0 ? null : Chain[^1];

    /// <summary>A root value as readers of this language get it.</summary>
    public JsonNode? Value(string key)
    {
        for (var i = Chain.Count - 1; i >= 0; i--)
            if (Post.Translations[Chain[i]][PanelPost.RootId] is JsonObject root && root[key] is JsonObject translated
                && translated["value"] is { } value)
                return value;
        return Post.Root[key];
    }

    /// <summary>A root value this language's own translation gives (null in the original language, or when it gives none).</summary>
    public string? OwnText(string key) =>
        TranslationLanguage is { } language && Post.Translations[language][PanelPost.RootId] is JsonObject root
            && root[key] is JsonObject translated
            ? PanelPost.TextOf(translated["value"])
            : null;

    public string? Text(string key) => PanelPost.TextOf(Value(key));

    /// <summary>
    /// What readers of this language get for a text when its own translation gives none: the parent languages'
    /// translation, else the original's (the original language inherits nothing).
    /// </summary>
    public string? InheritedText(string key)
    {
        if (IsOriginal) return null;
        for (var i = Chain.Count - 2; i >= 0; i--)
            if (Post.Translations[Chain[i]][PanelPost.RootId] is JsonObject root && root[key] is JsonObject translated
                && PanelPost.TextOf(translated["value"]) is { } text)
                return text;
        return PanelPost.TextOf(Post.Root[key]);
    }

    public string? ImageId(string key) => PanelPost.IdOf(Post.Root[key]);

    public bool Flag(string key) => Post.Root[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    /// <summary>
    /// All the root's values in this language, with <paramref name="form"/> as a save of it would leave them: what the
    /// kind's value rules read, so a condition or a formula sees what is being typed. A post that keeps its body beside
    /// its values has it as <c>body</c>, as the renderer and the checks read it.
    /// </summary>
    public JsonObject ValuesWith(SeoForm form)
    {
        JsonObject values;
        if (IsOriginal)
            values = Post.RootWith(form);
        else
        {
            values = (JsonObject)Post.Root.DeepClone();
            foreach (var language in Chain)
                if (Post.Translations[language][PanelPost.RootId] is JsonObject root)
                    foreach (var (key, translated) in root)
                        if (translated is JsonObject t && t["value"] is { } value)
                            values[key] = value.DeepClone();
            foreach (var key in SeoKeys.Texts.Where(form.Changed))
            {
                if ((string.IsNullOrWhiteSpace(form.Text(key)) ? InheritedText(key) : form.Text(key)!.Trim()) is { } text)
                    values[key] = text;
                else
                    values.Remove(key);
            }
        }
        if (!values.ContainsKey("body") && !string.IsNullOrWhiteSpace(Post.Body)) values["body"] = Post.Body;
        return values;
    }

    /// <summary>The headline: the <c>headline</c> value, else <c>name</c>, else the post's title.</summary>
    public string Headline => Text(SeoKeys.Headline) ?? Text(SeoKeys.Name) ?? Post.Title;

    /// <summary>This language's slug, else the original's.</summary>
    public string? Slug => Post.Slugs.GetValueOrDefault(Culture) ?? Post.Slugs.GetValueOrDefault(Post.OriginalLanguage);

    /// <summary>The form the panel edits, filled with this language's values.</summary>
    public SeoForm Form()
    {
        var form = new SeoForm();
        foreach (var key in SeoKeys.Texts)
            form.SetText(key, IsOriginal ? Text(key) : OwnText(key));
        foreach (var key in SeoKeys.Images) form.SetImage(key, ImageId(key));
        form.Canonical = PanelPost.TextOf(Post.Root[SeoKeys.Canonical]);
        form.Noindex = Flag(SeoKeys.Noindex);
        form.MarkSaved();
        return form;
    }
}
