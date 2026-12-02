using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Nodes;
using soft.square.net.Seo.Linking.Rendering;

[assembly: DisplayNode(RelatedPostsNode.Kind, typeof(RelatedPostsNode), Amp = typeof(RelatedPostsNode), Title = "Related posts")]

namespace soft.square.net.Seo.Linking.Rendering;

/// <summary>
/// The <c>seo.related</c> display node (operations.md, "Related posts"): a list of the post's related posts, placed by
/// designers like any node. The posts come from the host's <see cref="SeoRenderScope.Related"/> when it fetched them,
/// otherwise from the registered <see cref="IRelatedPostSource"/> (Module.Seo's API): the posts the editors pinned
/// (<c>relatedPinned</c>), never the hidden ones (<c>relatedHidden</c>), then published posts sharing the post's concepts
/// (more shared first, the same section first, newest first).
/// <para>Options (the node's <c>options</c>): <c>limit</c>, how many (default 5, at most 20). The node's <c>label</c>
/// per language names the list (default "Related" / "اقرأ أيضًا"). Nothing is written when there is nothing to list.
/// The list is marked <c>data-keyword-links="off"</c> and its title is not a heading, so it changes neither the body's
/// keyword links nor the page's outline. The same markup is valid AMP.</para>
/// </summary>
public sealed class RelatedPostsNode : ComponentBase
{
    public const string Kind = "seo.related";

    /// <summary>The post's values naming the posts pinned to and hidden from the list.</summary>
    public const string PinnedKey = "relatedPinned";
    public const string HiddenKey = "relatedHidden";

    [Parameter] public DisplayNodeContext Context { get; set; } = default!;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private IReadOnlyList<RelatedPost> _posts = [];

    protected override async Task OnInitializedAsync()
    {
        var scope = Services.GetService<SeoRenderScope>();
        var query = QueryFor(Context, scope);
        if (scope?.Related is { } fetched)
        {
            _posts = [.. fetched.Take(query.Limit)];
            return;
        }
        if (Services.GetService<IRelatedPostSource>() is not { } source) return;
        try { _posts = [.. (await source.RelatedAsync(query, CancellationToken.None)).Take(query.Limit)]; }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            _posts = []; // a page is never lost to its related posts
        }
    }

    /// <summary>The query the node asks with: the scope's post and concepts, else the post's own Keyword values.</summary>
    public static RelatedPostsQuery QueryFor(DisplayNodeContext context, SeoRenderScope? scope)
    {
        var values = context.Content.Content;
        var concepts = scope?.Concepts is { Count: > 0 } known ? known : KeywordValues(context.Content, context.Field);
        return new RelatedPostsQuery(
            scope?.PostId,
            concepts,
            KeywordLinkRequests.Strings(KeywordLinkRequests.Property(values, PinnedKey)),
            KeywordLinkRequests.Strings(KeywordLinkRequests.Property(values, HiddenKey)),
            scope?.Section,
            LimitOf(context.Node),
            context.Culture);
    }

    /// <summary>The ids the content's Keyword values name (the root's: the post's concepts).</summary>
    public static IReadOnlyList<string> KeywordValues(RenderContent content, RenderField field) =>
        [.. field.Properties.Where(p => p.Kind == PropertyKind.Keyword)
            .SelectMany(p => KeywordLinkRequests.Strings(KeywordLinkRequests.Property(content.Content, p.Key)))
            .Distinct(StringComparer.Ordinal)];

    /// <summary>The node's <c>options.limit</c>, between 1 and <see cref="RelatedPostsQuery.MaxLimit"/>.</summary>
    public static int LimitOf(DisplayNode node)
    {
        if (node.Options is { ValueKind: JsonValueKind.Object } options && KeywordLinkRequests.Property(options, "limit") is { } limit)
        {
            if (limit.ValueKind == JsonValueKind.Number && limit.TryGetInt32(out var n)) return Math.Clamp(n, 1, RelatedPostsQuery.MaxLimit);
            if (limit.ValueKind == JsonValueKind.String && int.TryParse(limit.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s))
                return Math.Clamp(s, 1, RelatedPostsQuery.MaxLimit);
        }
        return RelatedPostsQuery.DefaultLimit;
    }

    /// <summary>The list's title: the node's label in the page's language (or its primary language), else the default.</summary>
    public static string TitleOf(DisplayNode node, string culture)
    {
        var primary = culture.Split('-')[0].ToLowerInvariant();
        if (node.Label is { Count: > 0 } labels)
        {
            if (labels.TryGetValue(culture, out var exact) && !string.IsNullOrWhiteSpace(exact)) return exact;
            if (labels.TryGetValue(primary, out var near) && !string.IsNullOrWhiteSpace(near)) return near;
        }
        return primary == "ar" ? "اقرأ أيضًا" : "Related";
    }

    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        var posts = _posts.Where(p => !string.IsNullOrWhiteSpace(p.Url) && !string.IsNullOrWhiteSpace(p.Title)).ToList();
        if (posts.Count == 0) return;
        b.OpenElement(0, "aside");
        b.AddAttribute(1, "class", "seo-related");
        b.AddAttribute(2, "data-keyword-links", "off");
        if (Context.Node.Id is { } id) b.AddAttribute(3, "data-node-id", id);
        b.OpenElement(4, "p");
        b.AddAttribute(5, "class", "seo-related-title");
        b.AddContent(6, TitleOf(Context.Node, Context.Culture));
        b.CloseElement();
        b.OpenElement(7, "ul");
        b.AddAttribute(8, "class", "seo-related-list");
        foreach (var post in posts)
        {
            b.OpenElement(10, "li");
            b.OpenElement(11, "a");
            b.AddAttribute(12, "href", post.Url);
            b.AddAttribute(13, "class", "seo-related-link");
            b.AddAttribute(14, "data-post-id", post.PostId);
            b.AddContent(15, post.Title);
            b.CloseElement();
            b.CloseElement();
        }
        b.CloseElement();
        if (Context.Nested is { } nested) b.AddContent(20, nested);
        b.CloseElement();
    }
}
