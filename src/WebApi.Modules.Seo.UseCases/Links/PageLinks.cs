using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using soft.square.net.Seo.Linking;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Links;

/// <summary>A link read from a rendered page.</summary>
/// <param name="Href">As written.</param>
/// <param name="Path">Its path when it points at the site (<see cref="LinkPaths.Normalize"/>), else null.</param>
/// <param name="Anchor">The words it wraps (white space collapsed).</param>
/// <param name="Keyword">Added by the keyword linker.</param>
/// <param name="ConceptId">The concept a keyword link links.</param>
/// <param name="Rel">Its <c>rel</c>.</param>
public sealed record PageLink(string Href, string? Path, string Anchor, bool Keyword, string? ConceptId, string? Rel);

/// <summary>
/// Reads the links of a rendered page for the link graph (operations.md, "Internal linking"): every <c>&lt;a href&gt;</c>
/// of the body, except the <c>seo.related</c> list (generated, it would make every post link to its neighbours) and
/// links to the page itself.
/// </summary>
public static class PageLinks
{
    /// <summary>The most links kept of one page.</summary>
    public const int MaxLinks = 500;

    public static IReadOnlyList<PageLink> Read(string html, IReadOnlyCollection<string>? siteHosts, string? ownPath = null)
    {
        var document = new HtmlParser().ParseDocument(html ?? "");
        var root = (IElement?)document.Body ?? document.DocumentElement;
        if (root is null) return [];
        var links = new List<PageLink>();
        foreach (var a in root.QuerySelectorAll("a[href]"))
        {
            if (a.Closest(".seo-related") is not null) continue;
            var href = a.GetAttribute("href")!.Trim();
            if (href.Length == 0) continue;
            var path = LinkPaths.Normalize(href, siteHosts);
            if (path is null && !IsAbsoluteWeb(href)) continue; // #top, mailto:, tel:, javascript:
            if (path is not null && ownPath is not null && path == ownPath) continue;
            var classes = a.ClassList;
            var keyword = classes.Contains(KeywordLinker.CssClass);
            links.Add(new PageLink(href, path, Collapse(a.TextContent), keyword,
                keyword ? a.GetAttribute(KeywordLinker.ConceptAttribute) : null, a.GetAttribute("rel")));
            if (links.Count == MaxLinks) break;
        }
        return links;
    }

    /// <summary>The page's title in its language: its <c>&lt;h1&gt;</c>, else its <c>&lt;title&gt;</c>.</summary>
    public static string? Title(string html)
    {
        var document = new HtmlParser().ParseDocument(html ?? "");
        var h1 = document.QuerySelector("h1")?.TextContent;
        var text = Collapse(string.IsNullOrWhiteSpace(h1) ? document.Title : h1);
        return text.Length == 0 ? null : text;
    }

    private static bool IsAbsoluteWeb(string href) =>
        Uri.TryCreate(href.StartsWith("//", StringComparison.Ordinal) ? "https:" + href : href, UriKind.Absolute, out var u)
        && u.Scheme is "http" or "https";

    private static string Collapse(string? text) =>
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
