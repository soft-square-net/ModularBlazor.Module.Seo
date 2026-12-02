using System.Globalization;
using System.Net;
using System.Text;

namespace soft.square.net.Seo.Linking;

/// <summary>
/// Adds keyword links to a post's rendered body (design.md, "Keyword links"; docs/linking.md):
/// <list type="bullet">
/// <item>on whole-word matches of the concepts' labels in the post's language, longest label first (Arabic labels
/// also after the proclitics joined to them, see <see cref="LabelForms"/>);</item>
/// <item>on the first occurrence of each concept that can be linked, up to the policy's links per post (the post's
/// own links count first);</item>
/// <item>never inside a heading, a link, a quotation, a caption, code, or an element marked
/// <c>data-keyword-links="off"</c>;</item>
/// <item>to the concept's tag page, or without tag pages (or without a slug) to its first <c>sameAs</c> with the
/// policy's <c>rel</c>; a concept with neither is not linked;</item>
/// <item>with the <c>keyword-link</c> class and the concept's id in <c>data-concept-id</c>;</item>
/// <item>skipping the post's exceptions, and doing nothing when the policy or the post turns keyword links off.</item>
/// </list>
/// The body is copied as it is: the linker only inserts <c>&lt;a&gt;</c> and <c>&lt;/a&gt;</c> around words of one
/// text node, so the markup stays as valid as it was. Running it again on its own output adds nothing.
/// <para>Two ways in: <see cref="Link"/> for a whole body, and <see cref="Begin"/> for a renderer that hands its rich
/// text over piece by piece (DynamicFields' body hook): one session per post keeps the concepts already linked and the
/// links left across the pieces.</para>
/// </summary>
public static class KeywordLinker
{
    /// <summary>The class every keyword link has.</summary>
    public const string CssClass = "keyword-link";

    /// <summary>The attribute that carries the linked concept's id.</summary>
    public const string ConceptAttribute = "data-concept-id";

    /// <summary>An element with this attribute set to <c>off</c> is never linked inside.</summary>
    public const string OptOutAttribute = "data-keyword-links";

    /// <summary>Links a whole body. The links the body already has count against the policy's links per post first.</summary>
    public static KeywordLinkResult Link(string html, KeywordLinkRequest request)
    {
        ArgumentNullException.ThrowIfNull(html);
        var session = Begin(request, CountOwnLinks(html));
        var linked = session.LinkHtml(html);
        return new KeywordLinkResult(linked, session.Links);
    }

    /// <summary>
    /// Starts linking one post whose body comes in pieces. <paramref name="ownLinks"/> is the number of links the
    /// post's body has of its own (<see cref="CountOwnLinks"/> over the whole body), which the policy's limit counts
    /// first; a piece's own links are not counted again.
    /// </summary>
    public static KeywordLinkSession Begin(KeywordLinkRequest request, int ownLinks = 0)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new KeywordLinkSession(request, ownLinks);
    }

    /// <summary>The links of a body that are not keyword links: <c>&lt;a href&gt;</c> without the <see cref="CssClass"/> class.</summary>
    public static int CountOwnLinks(string html)
    {
        var count = 0;
        foreach (var segment in HtmlScanner.Scan(html))
        {
            if (segment is { Kind: SegmentKind.StartTag, Name: "a" } && segment.Attributes!.ContainsKey("href") && !IsKeywordLink(segment.Attributes!))
                count++;
        }
        return count;
    }

    internal static bool IsKeywordLink(IReadOnlyDictionary<string, string> attributes) =>
        attributes.TryGetValue("class", out var classes)
        && classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(CssClass, StringComparer.Ordinal);
}

/// <summary>
/// Linking one post: the concepts already linked and the links left carry from one piece of the body to the next, in
/// the order the pieces are given (the page's order). Not thread-safe; one per post render.
/// </summary>
public sealed class KeywordLinkSession
{
    /// <summary>Elements nothing inside of is linked: headings, links, quotations, captions, code, forms, embedded content.</summary>
    internal static readonly HashSet<string> SkipZones = new(StringComparer.Ordinal)
    {
        "h1", "h2", "h3", "h4", "h5", "h6", "a", "blockquote", "q", "cite", "figcaption", "caption", "code", "pre",
        "kbd", "samp", "var", "button", "select", "option", "textarea", "label", "svg", "math", "template", "head", "title",
        "script", "style", "noscript", "iframe", "object"
    };

    /// <summary>Inline elements: a word can run across them (<c>&lt;b&gt;Cai&lt;/b&gt;ro</c>), so their edges are not word edges.</summary>
    private static readonly HashSet<string> Inline = new(StringComparer.Ordinal)
    {
        "a", "abbr", "b", "bdi", "bdo", "cite", "code", "data", "del", "dfn", "em", "font", "i", "ins", "kbd", "mark", "q",
        "s", "samp", "small", "span", "strong", "sub", "sup", "time", "u", "var"
    };

    private static readonly HashSet<string> Void = new(StringComparer.Ordinal)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "keygen", "link", "meta", "param", "source", "track", "wbr"
    };

    private readonly KeywordLinkRequest _request;
    private readonly TextInfo _casing;
    private readonly List<LabelForm> _forms;
    private readonly KeywordLinkConcept[] _concepts;
    private readonly (string Href, bool External)?[] _targets;
    private readonly bool[] _excepted;
    private readonly HashSet<int> _linked = [];
    private readonly HashSet<string> _linkedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<KeywordLink> _links = [];
    private readonly bool _off;
    private int _left;

    internal KeywordLinkSession(KeywordLinkRequest request, int ownLinks)
    {
        _request = request;
        _casing = Culture(request.Culture).TextInfo;
        var settings = request.Settings ?? KeywordLinkSettings.Starter;
        _off = !settings.Enabled || !request.PostKeywordLinks;
        _left = Math.Max(0, settings.MaxLinks - Math.Max(0, ownLinks));

        _concepts = [.. (request.Concepts ?? []).Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Id))];
        var exceptions = new HashSet<string>((request.Exceptions ?? []).Where(e => e is not null).Select(e => e.Trim()), StringComparer.OrdinalIgnoreCase);
        _excepted = [.. _concepts.Select(c => exceptions.Contains(c.Id.Trim()))];
        _targets = [.. _concepts.Select(c => Target(c, settings))];

        var labels = new List<(int, string)>();
        for (var i = 0; i < _concepts.Length; i++)
        {
            foreach (var label in new[] { _concepts[i].Label }.Concat(_concepts[i].AlternativeLabels ?? []))
            {
                if (string.IsNullOrWhiteSpace(label)) continue;
                labels.Add((i, TextFold.Label(label, _casing)));
            }
        }
        _forms = LabelForms.Build(labels);
    }

    /// <summary>The links added so far, in the order they appear.</summary>
    public IReadOnlyList<KeywordLink> Links => _links;

    /// <summary>How many more links the policy allows on this post.</summary>
    public int LinksLeft => _off ? 0 : _left;

    /// <summary>Links one piece of rendered HTML (a rich text value, a paragraph). Returns it unchanged when nothing matched.</summary>
    public string LinkHtml(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (_off || html.Length == 0) return html;

        var runs = Runs(html);
        var insertions = new List<(int Start, int End, string Open)>();
        for (var r = 0; r < runs.Count; r++)
        {
            var run = runs[r];
            if (run.Skipped || _left == 0 || _forms.Count == 0) continue;
            var before = run.JoinedBefore && r > 0 && runs[r - 1].Folded.Length > 0 ? runs[r - 1].Folded[^1] : ' ';
            var after = r + 1 < runs.Count && runs[r + 1].JoinedBefore && runs[r + 1].Folded.Length > 0 ? runs[r + 1].Folded[0] : ' ';
            Match(run, before, after, insertions);
        }
        if (insertions.Count == 0) return html;

        var result = new StringBuilder(html.Length + insertions.Count * 96);
        var at = 0;
        foreach (var (start, end, open) in insertions)
        {
            result.Append(html, at, start - at).Append(open).Append(html, start, end - start).Append("</a>");
            at = end;
        }
        result.Append(html, at, html.Length - at);
        return result.ToString();
    }

    /// <summary>Links a piece of plain text (not HTML): it is encoded, and the result is HTML.</summary>
    public string LinkText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return LinkHtml(WebUtility.HtmlEncode(text));
    }

    // ---- Reading the fragment ----

    private sealed class Run
    {
        public required int[] Offsets { get; init; }   // decoded index → fragment offset (+ end)
        public required string Folded { get; init; }
        public required int[] Sources { get; init; }   // folded index → decoded index (+ end)
        public required string Decoded { get; init; }
        public bool Skipped { get; init; }
        public bool JoinedBefore { get; init; }        // only inline tags between this run and the one before
    }

    private List<Run> Runs(string html)
    {
        var runs = new List<Run>();
        var open = new List<(string Name, bool Skip)>();
        var skipping = 0;
        var joined = false;
        foreach (var segment in HtmlScanner.Scan(html))
        {
            switch (segment.Kind)
            {
                case SegmentKind.Text:
                {
                    var (decoded, offsets) = HtmlScanner.Decode(html, segment.Start, segment.End);
                    var (folded, sources) = TextFold.Fold(decoded, _casing);
                    runs.Add(new Run { Offsets = offsets, Folded = folded, Sources = sources, Decoded = decoded, Skipped = skipping > 0, JoinedBefore = joined });
                    joined = true;
                    break;
                }
                case SegmentKind.StartTag:
                {
                    var name = segment.Name!;
                    if (!Inline.Contains(name)) joined = false;
                    if (name == "a" && KeywordLinker.IsKeywordLink(segment.Attributes!)
                        && segment.Attributes!.TryGetValue(KeywordLinker.ConceptAttribute, out var id))
                        Already(id);
                    if (segment.SelfClosing || Void.Contains(name)) break;
                    var skip = SkipZones.Contains(name)
                        || (segment.Attributes!.TryGetValue(KeywordLinker.OptOutAttribute, out var optOut) && optOut.Trim().Equals("off", StringComparison.OrdinalIgnoreCase));
                    open.Add((name, skip));
                    if (skip) skipping++;
                    break;
                }
                case SegmentKind.EndTag:
                {
                    var name = segment.Name!;
                    if (!Inline.Contains(name)) joined = false;
                    var at = open.FindLastIndex(o => o.Name == name);
                    if (at < 0) break;
                    for (var i = open.Count - 1; i >= at; i--)
                        if (open[i].Skip) skipping--;
                    open.RemoveRange(at, open.Count - at);
                    break;
                }
                default:
                    // Comments keep a word together; raw text (script, style) and declarations do not.
                    if (!html.AsSpan(segment.Start).StartsWith("<!--")) joined = false;
                    break;
            }
        }
        return runs;
    }

    /// <summary>A keyword link already in the body (the linker ran before): its concept counts as linked, and against the limit.</summary>
    private void Already(string id)
    {
        if (!_linkedIds.Add(id.Trim())) return;
        for (var i = 0; i < _concepts.Length; i++)
            if (string.Equals(_concepts[i].Id.Trim(), id.Trim(), StringComparison.OrdinalIgnoreCase)) _linked.Add(i);
        _left = Math.Max(0, _left - 1);
    }

    // ---- Matching ----

    private void Match(Run run, char before, char after, List<(int, int, string)> insertions)
    {
        var text = run.Folded;
        var i = 0;
        while (i < text.Length && _left > 0)
        {
            var previous = i == 0 ? before : text[i - 1];
            // Matches start where a word starts.
            if (text[i] == ' ' || TextFold.IsWordChar(previous) || FormAt(text, i, after) is not { } form)
            {
                i++;
                continue;
            }
            var end = i + form.Text.Length;
            if (CanLink(form.Concept))
            {
                var decodedStart = run.Sources[i];
                var decodedEnd = run.Sources[end];
                var start = run.Offsets[decodedStart];
                var stop = run.Offsets[decodedEnd];
                var concept = _concepts[form.Concept];
                var (href, external) = _targets[form.Concept]!.Value;
                insertions.Add((start, stop, Open(concept, href, external)));
                _links.Add(new KeywordLink(concept.Id, href, run.Decoded[decodedStart..decodedEnd], external));
                _linked.Add(form.Concept);
                _linkedIds.Add(concept.Id.Trim());
                _left--;
            }
            // A concept that may not be linked here still takes its words: a shorter label inside them is not linked.
            i = end;
        }
    }

    /// <summary>The longest label form that is a whole word (or words) at <paramref name="i"/>.</summary>
    private LabelForm? FormAt(string text, int i, char after)
    {
        foreach (var form in _forms)
        {
            if (form.Text[0] != text[i] || text.Length - i < form.Text.Length) continue;
            if (string.CompareOrdinal(text, i, form.Text, 0, form.Text.Length) != 0) continue;
            var end = i + form.Text.Length;
            var next = end < text.Length ? text[end] : after;
            if (TextFold.IsWordChar(next) && TextFold.IsWordChar(form.Text[^1])) continue;
            return form;
        }
        return null;
    }

    private bool CanLink(int concept) =>
        !_linked.Contains(concept) && !_excepted[concept] && _targets[concept] is not null;

    private string Open(KeywordLinkConcept concept, string href, bool external)
    {
        var rel = external && !string.IsNullOrWhiteSpace(_request.Settings?.Rel) ? $" rel=\"{Attribute(_request.Settings!.Rel!.Trim())}\"" : "";
        return $"<a href=\"{Attribute(href)}\" class=\"{KeywordLinker.CssClass}\" {KeywordLinker.ConceptAttribute}=\"{Attribute(concept.Id.Trim())}\"{rel}>";
    }

    private static string Attribute(string value) => WebUtility.HtmlEncode(value);

    /// <summary>The concept's tag page when the tenant has tag pages and the concept a slug; else its first http(s) <c>sameAs</c>.</summary>
    internal static (string Href, bool External)? Target(KeywordLinkConcept concept, KeywordLinkSettings settings)
    {
        if (TagPage(settings.TagPrefix, concept.Slug) is { } page) return (page, false);
        foreach (var link in concept.SameAs ?? [])
        {
            if (Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
                return (uri.AbsoluteUri, true);
        }
        return null;
    }

    internal static string? TagPage(string? prefix, string? slug)
    {
        if (string.IsNullOrWhiteSpace(prefix) || string.IsNullOrWhiteSpace(slug)) return null;
        var path = prefix.Trim().Trim('/');
        var page = Uri.EscapeDataString(slug.Trim().Trim('/'));
        return path.Length == 0 ? "/" + page : "/" + path + "/" + page;
    }

    private static CultureInfo Culture(string? name)
    {
        try { return string.IsNullOrWhiteSpace(name) ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(name.Trim()); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }
}
