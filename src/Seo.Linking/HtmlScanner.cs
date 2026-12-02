using System.Net;

namespace soft.square.net.Seo.Linking;

internal enum SegmentKind { Text, StartTag, EndTag, Other }

/// <summary>
/// One piece of an HTML fragment, as offsets into it. A start tag knows its name (lower case), whether it closes
/// itself, and its attributes (decoded); a raw-text element's content (<c>script</c>, <c>style</c>, ...) is
/// <see cref="SegmentKind.Other"/>, as are comments and declarations.
/// </summary>
internal readonly record struct Segment(SegmentKind Kind, int Start, int End, string? Name = null, bool SelfClosing = false,
    IReadOnlyDictionary<string, string>? Attributes = null);

/// <summary>
/// A small, forgiving HTML tokenizer for rendered fragments. It never rewrites anything: the linker copies the
/// fragment as it is and only inserts its links, so markup it does not understand stays byte for byte.
/// </summary>
internal static class HtmlScanner
{
    /// <summary>Elements whose content is not markup: read up to their end tag and never linked.</summary>
    private static readonly HashSet<string> RawText = new(StringComparer.Ordinal)
    {
        "script", "style", "textarea", "title", "xmp", "iframe", "noembed", "noframes", "noscript", "plaintext"
    };

    public static List<Segment> Scan(string html)
    {
        var segments = new List<Segment>();
        var i = 0;
        var textStart = 0;
        while (i < html.Length)
        {
            if (html[i] != '<' || i + 1 >= html.Length)
            {
                i++;
                continue;
            }
            var next = html[i + 1];
            int end;
            Segment segment;
            if (next == '!' || next == '?')
            {
                end = html.AsSpan(i).StartsWith("<!--")
                    ? IndexAfter(html, "-->", i + 4)
                    : IndexAfter(html, ">", i + 2);
                segment = new Segment(SegmentKind.Other, i, end);
            }
            else if (next == '/' && i + 2 < html.Length && char.IsAsciiLetter(html[i + 2]))
            {
                var nameEnd = NameEnd(html, i + 2);
                end = IndexAfter(html, ">", nameEnd);
                segment = new Segment(SegmentKind.EndTag, i, end, html[(i + 2)..nameEnd].ToLowerInvariant());
            }
            else if (char.IsAsciiLetter(next))
            {
                var nameEnd = NameEnd(html, i + 1);
                var name = html[(i + 1)..nameEnd].ToLowerInvariant();
                var (attributes, tagEnd, selfClosing) = Attributes(html, nameEnd);
                end = tagEnd;
                segment = new Segment(SegmentKind.StartTag, i, end, name, selfClosing, attributes);
            }
            else
            {
                i++; // a '<' that starts nothing is text
                continue;
            }

            if (textStart < i) segments.Add(new Segment(SegmentKind.Text, textStart, i));
            segments.Add(segment);
            i = end;

            // A raw-text element's content runs to its end tag.
            if (segment is { Kind: SegmentKind.StartTag, SelfClosing: false } && RawText.Contains(segment.Name!))
            {
                var close = IndexOfEndTag(html, segment.Name!, i);
                if (close > i) segments.Add(new Segment(SegmentKind.Other, i, close));
                i = close;
            }
            textStart = i;
        }
        if (textStart < html.Length) segments.Add(new Segment(SegmentKind.Text, textStart, html.Length));
        return segments;
    }

    private static int NameEnd(string html, int i)
    {
        while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] is not ('/' or '>')) i++;
        return i;
    }

    private static int IndexAfter(string html, string value, int from)
    {
        var at = html.IndexOf(value, Math.Min(from, html.Length), StringComparison.Ordinal);
        return at < 0 ? html.Length : at + value.Length;
    }

    private static int IndexOfEndTag(string html, string name, int from)
    {
        var at = from;
        while ((at = html.IndexOf("</", at, StringComparison.Ordinal)) >= 0)
        {
            if (string.Compare(html, at + 2, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0
                && (at + 2 + name.Length >= html.Length || html[at + 2 + name.Length] is '>' or '/' || char.IsWhiteSpace(html[at + 2 + name.Length])))
                return at;
            at += 2;
        }
        return html.Length;
    }

    /// <summary>A start tag's attributes, from after its name to its <c>&gt;</c>.</summary>
    private static (Dictionary<string, string> Attributes, int End, bool SelfClosing) Attributes(string html, int i)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        var selfClosing = false;
        while (i < html.Length)
        {
            var c = html[i];
            if (c == '>') return (attributes, i + 1, selfClosing);
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/') { selfClosing = true; i++; continue; }
            selfClosing = false;

            var nameStart = i;
            while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] is not ('/' or '>' or '=')) i++;
            if (i == nameStart) { i++; continue; } // a stray '=': skip it
            var name = html[nameStart..i].ToLowerInvariant();
            while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
            var value = "";
            if (i < html.Length && html[i] == '=')
            {
                i++;
                while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
                if (i < html.Length && html[i] is '"' or '\'')
                {
                    var quote = html[i];
                    var close = html.IndexOf(quote, i + 1);
                    if (close < 0) close = html.Length;
                    value = html[(i + 1)..close];
                    i = Math.Min(close + 1, html.Length);
                }
                else
                {
                    var valueStart = i;
                    while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] != '>') i++;
                    value = html[valueStart..i];
                }
            }
            attributes.TryAdd(name, WebUtility.HtmlDecode(value));
        }
        return (attributes, html.Length, selfClosing);
    }

    /// <summary>
    /// A text segment decoded (character references resolved), with each decoded character's offset in the fragment,
    /// plus one more for the segment's end: a match in the decoded text maps back to the exact source characters.
    /// </summary>
    public static (string Text, int[] Offsets) Decode(string html, int start, int end)
    {
        var text = new System.Text.StringBuilder(end - start);
        var offsets = new List<int>(end - start + 1);
        var i = start;
        while (i < end)
        {
            if (html[i] == '&')
            {
                var semicolon = html.IndexOf(';', i + 1, Math.Min(40, end - i - 1));
                if (semicolon > i + 1)
                {
                    var entity = html[i..(semicolon + 1)];
                    var decoded = WebUtility.HtmlDecode(entity);
                    if (decoded != entity)
                    {
                        foreach (var ch in decoded)
                        {
                            text.Append(ch);
                            offsets.Add(i);
                        }
                        i = semicolon + 1;
                        continue;
                    }
                }
            }
            text.Append(html[i]);
            offsets.Add(i);
            i++;
        }
        offsets.Add(end);
        return (text.ToString(), [.. offsets]);
    }
}
