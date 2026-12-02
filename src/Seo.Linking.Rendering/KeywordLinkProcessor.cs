using System.Text.Json;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Seo.Linking.Rendering;

/// <summary>
/// What a host knows about the post it is about to render, for Module.Seo's parts of the page. Scoped (one per request):
/// the host fills it before rendering, the keyword-link hook and the <c>seo.related</c> node read it during the render.
/// Empty, it links nothing and <c>seo.related</c> asks its source with what the page itself holds.
/// </summary>
public sealed class SeoRenderScope
{
    /// <summary>The keyword links of this render (<see cref="KeywordLinkRequests"/>); null: no keyword links.</summary>
    public KeywordLinkRequest? KeywordLinks { get; set; }

    /// <summary>The post being rendered (Content's id), so <c>seo.related</c> never lists the post itself.</summary>
    public string? PostId { get; set; }

    /// <summary>Its permanent public id, when the host has it.</summary>
    public string? PublicId { get; set; }

    /// <summary>The post's concepts (ids), when the host has them; otherwise <c>seo.related</c> reads the post's Keyword values.</summary>
    public IReadOnlyList<string>? Concepts { get; set; }

    /// <summary>The post's section (primary category), which ranks related posts of the same section first.</summary>
    public string? Section { get; set; }

    /// <summary>
    /// The related posts, when the host fetched them before the render (the check does); null: <c>seo.related</c> asks the
    /// registered <see cref="IRelatedPostSource"/>.
    /// </summary>
    public IReadOnlyList<RelatedPost>? Related { get; set; }

    /// <summary>The keyword links the last render added, in page order (for the link graph and the check).</summary>
    public IReadOnlyList<KeywordLink> LinksAdded { get; set; } = [];
}

/// <summary>
/// <c>Seo.Linking</c> in DynamicFields' body hook: links the post's concepts in the running text of every render, the
/// first occurrence of each, up to the policy's links per post (counting the post's own links first). One
/// <see cref="KeywordLinkSession"/> per render, kept in the render's <see cref="RichTextContext.State"/>, so "first
/// occurrence" and the limit hold across all the body's pieces in page order.
/// <para>Runs only on <see cref="RichTextPlace.Body"/> (the hook's default); the linker skips headings, links,
/// quotations, captions and code inside the text itself, and anything marked <c>data-keyword-links="off"</c>. A link
/// (<c>&lt;a href class data-concept-id rel&gt;</c>) is valid on AMP pages too. No language token is added to tag page
/// paths: the site adds the language subfolder.</para>
/// </summary>
public sealed class KeywordLinkProcessor : IRichTextProcessor
{
    /// <summary>The key of the render's session in <see cref="RichTextContext.State"/>.</summary>
    public const string StateKey = "seo.keyword-links";

    /// <summary>Late: after hooks that change the text, before none that add links of their own.</summary>
    public const int RunOrder = 1000;

    private readonly SeoRenderScope? _scope;
    private readonly KeywordLinkRequest? _request;

    /// <summary>For the services: the request comes from the request's <see cref="SeoRenderScope"/>.</summary>
    public KeywordLinkProcessor(SeoRenderScope scope) => _scope = scope;

    /// <summary>For one render (<c>DisplayRenderRequest.RichText</c>): links with this request.</summary>
    public KeywordLinkProcessor(KeywordLinkRequest request) => _request = request;

    public int Order => RunOrder;

    public bool Accepts(RichTextContext context) => context.Place == RichTextPlace.Body && Request is not null;

    public string Process(string html, RichTextContext context)
    {
        if (Request is not { } request || string.IsNullOrEmpty(html)) return html;
        if (context.State.TryGetValue(StateKey, out var kept) is false || kept is not KeywordLinkSession session)
        {
            session = KeywordLinker.Begin(request, OwnLinks(context.Root));
            context.State[StateKey] = session;
        }
        var linked = session.LinkHtml(html);
        if (_scope is not null) _scope.LinksAdded = [.. session.Links];
        return linked;
    }

    private KeywordLinkRequest? Request => _request ?? _scope?.KeywordLinks;

    /// <summary>
    /// The links the post has of its own (<see cref="KeywordLinker.CountOwnLinks"/> over every text value of the post and
    /// its blocks), which the policy's limit counts first. The hook sees the body one piece at a time, so the pieces still
    /// to come are counted from the values.
    /// </summary>
    public static int OwnLinks(RenderContent root)
    {
        var count = 0;
        void Value(JsonElement value, int depth)
        {
            if (depth > 8) return;
            switch (value.ValueKind)
            {
                case JsonValueKind.String:
                    if (value.GetString() is { } text && text.Contains("<a", StringComparison.OrdinalIgnoreCase))
                        count += KeywordLinker.CountOwnLinks(text);
                    break;
                case JsonValueKind.Array:
                    foreach (var item in value.EnumerateArray()) Value(item, depth + 1);
                    break;
                case JsonValueKind.Object:
                    foreach (var p in value.EnumerateObject()) Value(p.Value, depth + 1);
                    break;
            }
        }
        void Walk(RenderContent content, int depth)
        {
            if (depth > 12) return;
            Value(content.Content, 0);
            foreach (var child in content.Children ?? []) Walk(child, depth + 1);
        }
        Walk(root, 1);
        return count;
    }
}
