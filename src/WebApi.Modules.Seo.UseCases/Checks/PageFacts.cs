using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using soft.square.net.WebApi.Modules.Seo.Core.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>A heading of the rendered page: its level (1 to 6) and text.</summary>
public sealed record PageHeading(int Level, string Text);

/// <summary>
/// One piece of the body's text in reading order: a paragraph or list item with its words, or a break (a subheading or
/// the start of a section) that starts a new stretch.
/// </summary>
public sealed record BodyPiece(bool IsBreak, string Text, int Words);

/// <summary>An image of the rendered page: its address, alternative text and whether it is the lead image.</summary>
public sealed record PageImage(string? Src, string Alt, bool Lead);

/// <summary>
/// What the page rules read from the rendered page (the body the renderer wrote, <c>DisplayPageRenderer</c>): headings in
/// order, the body's paragraphs and breaks, and the images. The body is the text values the post's blocks render (a
/// paragraph's rich text, under a nested content's <c>data-df-field</c>) and the root's body value; the headline, the
/// standfirst, the byline, the dates, alternative texts and captions are not body text.
/// </summary>
public sealed class PageFacts
{
    private PageFacts(IReadOnlyList<PageHeading> headings, IReadOnlyList<BodyPiece> body, IReadOnlyList<PageImage> images)
    {
        Headings = headings;
        Body = body;
        Images = images;
    }

    public IReadOnlyList<PageHeading> Headings { get; }

    public IReadOnlyList<BodyPiece> Body { get; }

    public IReadOnlyList<PageImage> Images { get; }

    /// <summary>The body's words: its paragraphs and list items.</summary>
    public int BodyWords => Body.Sum(p => p.Words);

    /// <param name="html">The rendered body (<c>RenderedDisplay.Html</c>).</param>
    /// <param name="isBodyText">
    /// Whether a value is body text: the field's key (null for the post itself) and the value's key. A paragraph block's
    /// text is; an image block's alternative text and caption, which a starter layout prints as paragraphs, are not.
    /// </param>
    public static PageFacts Read(string html, Func<string?, string, bool> isBodyText)
    {
        var document = new HtmlParser().ParseDocument($"<!doctype html><html><body>{html}</body></html>");
        var page = document.Body!;
        var root = page.QuerySelector("[data-df-field]");

        var headings = page.QuerySelectorAll("h1,h2,h3,h4,h5,h6")
            .Select(h => new PageHeading(h.LocalName[1] - '0', Clean(h.TextContent))).ToList();

        var body = new List<BodyPiece>();
        var pieces = new List<IElement>(); // the element of each piece of body, for the reading order
        foreach (var element in page.QuerySelectorAll("h2,h3,h4,h5,h6,section,p,li"))
        {
            if (Excluded(element, root)) continue;
            if (element.LocalName == "section")
            {
                if (element.HasAttribute("data-df-field")) { body.Add(new BodyPiece(true, "", 0)); pieces.Add(element); }
                continue;
            }
            var (field, property) = Owner(element, root);
            if (element.LocalName[0] == 'h')
            {
                // A subheading: a heading block, a section's heading, a heading inside body text.
                if (field is not null || (property is not null && isBodyText(null, property)))
                {
                    body.Add(new BodyPiece(true, Clean(element.TextContent), 0));
                    pieces.Add(element);
                }
                continue;
            }
            if (property is null || !isBodyText(field, property)) continue;
            // A list item holding paragraphs is counted through them.
            if (element.LocalName == "li" && element.QuerySelector("p") is not null) continue;
            var text = Clean(element.TextContent);
            if (text.Length == 0) continue;
            body.Add(new BodyPiece(false, text, TextMeasure.Words(text)));
            pieces.Add(element);
        }

        // A body value holding bare text, with no paragraph in it: a rich text typed or migrated as plain text (the body
        // migration makes the old plain body a paragraph's text). Its text is one piece of the body, in reading order.
        foreach (var element in page.QuerySelectorAll("[data-df-property]"))
        {
            if (element.LocalName is "p" or "li" or "section" || element.LocalName is ['h', >= '1' and <= '6'] || Excluded(element, root)) continue;
            if (element.QuerySelector(BlockText) is not null || element.QuerySelector("[data-df-property]") is not null) continue;
            var (field, property) = Owner(element, root);
            if (property is null || !isBodyText(field, property)) continue;
            var text = Clean(element.TextContent);
            if (text.Length == 0) continue;
            var at = body.Count;
            for (var i = 0; i < pieces.Count; i++)
                if (pieces[i].CompareDocumentPosition(element).HasFlag(DocumentPositions.Preceding)) { at = i; break; }
            body.Insert(at, new BodyPiece(false, text, TextMeasure.Words(text)));
            pieces.Insert(at, element);
        }

        var images = page.QuerySelectorAll("img, amp-img")
            .Select(i => new PageImage(i.GetAttribute("src"), i.GetAttribute("alt") ?? "", i.GetAttribute("data-df-role") == "lead-image"))
            .ToList();
        return new PageFacts(headings, body, images);
    }

    /// <summary>The elements that hold body text themselves: a value holding one of these is counted through them.</summary>
    private const string BlockText = "p,li,h1,h2,h3,h4,h5,h6,section,blockquote,div,figure,ul,ol,table";

    /// <summary>In a caption, a header or footer, a byline or a date: never body text.</summary>
    private static bool Excluded(IElement element, IElement? root)
    {
        for (var e = element; e is not null && e != root; e = e.ParentElement)
            if (e.LocalName is "figcaption" or "header" or "footer" || e.HasAttribute("data-df-role")) return true;
        return false;
    }

    /// <summary>
    /// The value an element shows (the nearest <c>data-df-property</c>, itself or above) and the nested content it is in
    /// (the nearest <c>data-df-field</c> above that; null for the post itself).
    /// </summary>
    private static (string? Field, string? Property) Owner(IElement element, IElement? root)
    {
        string? property = null;
        for (var e = element; e is not null && e != root; e = e.ParentElement)
        {
            if (property is null && e.GetAttribute("data-df-property") is { } key) property = key;
            if (e != element && e.GetAttribute("data-df-field") is { } field) return (field, property);
        }
        return (null, property);
    }

    private static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
