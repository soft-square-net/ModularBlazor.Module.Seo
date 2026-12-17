using System.Globalization;
using System.Text.Json;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// Everything a page rule reads: the post in the language checked (its values, its original values, its slug), the
/// fields it is made with, what Storage said about its images, and the page the renderer wrote. Built once per check;
/// rules only read it.
/// </summary>
public sealed class CheckContext(PostLanguage post, RenderField rootField, IRenderCatalog catalog, RenderSources sources,
    RenderedDisplay rendered, PageFacts page, bool arabicMessages = false)
{
    private readonly LogicState _rootRules = ValueLogic.Evaluate(RenderLogic.ValuesOf(rootField), post.Tree.Content);

    public PostLanguage Post { get; } = post;

    /// <summary>
    /// The post in the language checked, as its fields' value rules leave it, which is what the renderer shows: a value its
    /// "show when" rule hides is not there, and a calculated value is the computed one, whatever is stored for it. Rules
    /// read values from here; <see cref="Post"/>'s trees are the values as stored.
    /// </summary>
    public RenderContent Tree { get; } = RenderLogic.Apply(post.Tree, catalog);

    /// <summary>The post in its original language, as its fields' value rules leave it.</summary>
    public RenderContent Original { get; } = RenderLogic.Apply(post.Original, catalog);

    public RenderField RootField { get; } = rootField;
    public IRenderCatalog Catalog { get; } = catalog;
    public RenderSources Sources { get; } = sources;
    public RenderedDisplay Rendered { get; } = rendered;
    public PageFacts Page { get; } = page;

    /// <summary>Messages in Arabic (the caller reads Arabic), else in English.</summary>
    public bool ArabicMessages { get; } = arabicMessages;

    /// <summary>What a rule could not see (in English, for support): the check's <c>notes</c>.</summary>
    public ICollection<string> Notes { get; } = new SortedSet<string>(StringComparer.Ordinal);

    /// <summary>The concepts the post's Keyword values name, each with the values naming it.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Named { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The keyword suggestions the editor dismissed on this post (concept ids, and <c>name:</c> keys).</summary>
    public IReadOnlySet<string> Dismissed { get; init; } = new HashSet<string>();

    /// <summary>
    /// The tenant's concepts the page's text names (wave 7b, <see cref="Suggestions.ConceptMatcher"/>), strongest first;
    /// null when they were not looked up (the rule is off, or Keywords did not answer).
    /// </summary>
    public IReadOnlyList<Suggestions.ConceptMatch>? Matches { get; set; }

    /// <summary>
    /// What DynamicFields says the post lacks for its kind's rich result; null when it was not asked (the rule is off) or
    /// did not answer.
    /// </summary>
    public RichResultCheck? RichResult { get; set; }

    /// <summary>
    /// The post's head values resolved with its kind's search and sharing defaults (W9 P2); null when DynamicFields was not
    /// asked or did not answer. Title, description and social card rules check these, so a post that relies on a default
    /// is checked on the text the page shows.
    /// </summary>
    public ResolvedSeoCheck? Resolved { get; set; }

    /// <summary>The page title from the kind's default template, when the post has no SEO title of its own.</summary>
    public ResolvedSeoValue? DefaultTitle => Text("seoTitle") is null && Resolved?.Title is { IsDefault: true } t ? t : null;

    /// <summary>The meta description from the kind's default template, when the post has no description of its own.</summary>
    public ResolvedSeoValue? DefaultDescription => Text("description") is null && Resolved?.Description is { IsDefault: true } d ? d : null;

    public string Culture => Post.Culture;
    public string PostKind => Post.Post.PostKind;

    /// <summary>The post's headline value: the field's title (its <c>headline</c>, else <c>name</c>).</summary>
    public string HeadlineKey => SeoRoles.TitleOf(RootField)?.Key ?? "headline";

    /// <summary>The post's lead image value (<c>image</c>), when its kind has one.</summary>
    public RenderProperty? LeadImage => SeoRoles.LeadImageOf(RootField);

    /// <summary>The root's values that are the post's body (<c>body</c>, the <c>articleBody</c> value).</summary>
    public IReadOnlySet<string> BodyKeys => BodyKeysOf(RootField);

    public static IReadOnlySet<string> BodyKeysOf(RenderField field)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal) { "body" };
        if (field.BySchema("articleBody", "text") is { } body) keys.Add(body.Key);
        return keys;
    }

    /// <summary>
    /// Which values of a post's tree are body text (<see cref="PageFacts.Read"/>): the root's body values, and in the
    /// nested contents every rich text value and every value published as schema.org <c>text</c> or <c>articleBody</c>
    /// (a paragraph, a line of text, a quotation); not alternative texts, captions, credits or names.
    /// </summary>
    public static Func<string?, string, bool> BodyTextOf(RenderContent root, IRenderCatalog catalog)
    {
        var rootField = catalog.Field(root.Field, root.FieldVersion);
        var rootKeys = rootField is null ? new HashSet<string> { "body" } : BodyKeysOf(rootField);
        var fields = new Dictionary<string, RenderField>(StringComparer.Ordinal);
        void Walk(RenderContent c, int depth)
        {
            if (depth > 12) return;
            if (depth > 1 && catalog.Field(c.Field, c.FieldVersion) is { } f) fields.TryAdd(c.Field, f);
            foreach (var child in c.Children ?? []) Walk(child, depth + 1);
        }
        Walk(root, 1);
        return (field, property) =>
            field is null
                ? rootKeys.Contains(property)
                : fields.GetValueOrDefault(field)?.Property(property) is { } p
                  && (p.Kind == PropertyKind.RichText || p.SchemaProperty is "text" or "articleBody");
    }

    /// <summary>The text of a root value in the language checked (a list of texts is joined), or null when empty or hidden.</summary>
    public string? Text(string key) => TextOf(Tree.Content, key);

    /// <summary>The text of a root value in the post's original language, or null when empty or hidden there.</summary>
    public string? OriginalText(string key) => TextOf(Original.Content, key);

    /// <summary>The id a root value names (an asset), or null when empty or hidden.</summary>
    public string? Id(string key) => IdOf(Tree.Content, key);

    /// <summary>
    /// Whether a root value takes a text of its own in the language checked: not when it is calculated from other values,
    /// and not while its "show when" rule hides it in that language.
    /// </summary>
    public bool TakesText(string key) => _rootRules.IsVisible(key) && !_rootRules.IsCalculated(key);

    public string Say(string english, string arabic, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, ArabicMessages ? arabic : english, args);

    public static string? TextOf(JsonElement content, string key)
    {
        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(key, out var value)) return null;
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Array => string.Join(' ', value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString())),
            _ => null
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public static string? IdOf(JsonElement content, string key)
    {
        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(key, out var value)) return null;
        var item = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().FirstOrDefault() : value;
        return item.ValueKind switch
        {
            JsonValueKind.String => item.GetString() is { Length: > 0 } id ? id : null,
            // An asset value may be an object with its id.
            JsonValueKind.Object when item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String => id.GetString(),
            _ => null
        };
    }
}

/// <summary>What a rule found, before the checker adds the rule's key, level and the language.</summary>
/// <param name="Message">What is wrong.</param>
/// <param name="Fix">How to fix it.</param>
/// <param name="Property">The value it is about.</param>
/// <param name="Content">The nested content's node id, when it is in a block.</param>
/// <param name="Measure">The measurement, when there is one.</param>
public sealed record RuleFinding(string Message, string? Fix = null, string? Property = null, string? Content = null, CheckMeasureDto? Measure = null);

/// <summary>
/// A page rule: measures one rule of the catalog (its key) on a checked post, with the limits the policy sets for the
/// post's kind and language. A rule returns what it found; the checker gives each finding the level.
/// </summary>
public interface IPageRule
{
    string Key { get; }

    IEnumerable<RuleFinding> Check(CheckContext context, IReadOnlyDictionary<string, int> limits);
}
