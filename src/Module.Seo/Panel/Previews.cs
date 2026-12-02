using System.Globalization;
using soft.square.net.Module.Seo.Measuring;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>A text as a preview shows it: the whole text, what fits, and its size against the limit.</summary>
/// <param name="Full">The whole text.</param>
/// <param name="Shown">What the preview shows: the whole text, or the part that fits with an ellipsis.</param>
/// <param name="Size">The whole text's size: pixels for the search result, characters for the social cards.</param>
/// <param name="Limit">The policy's limit in the same unit.</param>
public sealed record FittedText(string Full, string Shown, int Size, int Limit)
{
    public bool Truncated => Shown != Full;
    public bool Over => Size > Limit;
    public bool IsEmpty => Full.Length == 0;

    /// <summary>How full the limit is, 0 to 1 (for a meter).</summary>
    public double Share => Limit <= 0 ? 0 : Math.Min(1.0, (double)Size / Limit);
}

/// <summary>
/// The search-result preview: the title and the description measured in pixels exactly as the page rules measure them
/// (<see cref="TextMeasure"/>, the same source compiled into the panel: Arial, titles at 20 px, descriptions at 13 px,
/// Arabic letters by their joined widths), and cut where a search result would cut them.
/// </summary>
public static class SearchPreview
{
    /// <summary>What a cut text ends with (Google writes " ...": the ellipsis character measures the same, 1 em).</summary>
    public const string Ellipsis = "…";

    /// <summary>The page's title in a search result: cut to fit <paramref name="maxPixels"/> at 20 px.</summary>
    public static FittedText Title(string? text, int maxPixels) => Fit(text, maxPixels, TextMeasure.TitleFontPixels);

    /// <summary>The description in a search result: cut to fit <paramref name="maxPixels"/> at 13 px (its two lines).</summary>
    public static FittedText Description(string? text, int maxPixels) => Fit(text, maxPixels, TextMeasure.DescriptionFontPixels);

    /// <summary>
    /// <paramref name="text"/> as it fits <paramref name="maxPixels"/> at <paramref name="fontPixels"/>: the whole text
    /// when it fits; otherwise the most whole words that fit with " …" after them; a single word too wide is cut between
    /// characters (letters keep their marks).
    /// </summary>
    public static FittedText Fit(string? text, int maxPixels, double fontPixels)
    {
        var full = Clean(text);
        var size = TextMeasure.Pixels(full, fontPixels);
        if (size <= maxPixels || full.Length == 0) return new FittedText(full, full, size, maxPixels);
        return new FittedText(full, Cut(full, prefix => TextMeasure.Pixels(prefix, fontPixels) <= maxPixels), size, maxPixels);
    }

    /// <summary>
    /// The longest start of <paramref name="full"/>, at a word boundary when one fits, followed by the ellipsis, that
    /// <paramref name="fits"/> accepts (the ellipsis included).
    /// </summary>
    internal static string Cut(string full, Func<string, bool> fits)
    {
        var words = full.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var best = "";
        for (var n = 1; n <= words.Length; n++)
        {
            var prefix = string.Join(' ', words, 0, n);
            if (!fits(prefix + " " + Ellipsis)) break;
            best = prefix + " " + Ellipsis;
        }
        if (best.Length > 0) return best;

        // Not even the first word fits: cut it between characters (text elements, so marks stay on their letter).
        var elements = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(words.Length > 0 ? words[0] : full);
        while (e.MoveNext()) elements.Add(e.GetTextElement());
        for (var n = elements.Count - 1; n > 0; n--)
        {
            var candidate = string.Concat(elements.Take(n)) + Ellipsis;
            if (fits(candidate)) return candidate;
        }
        return Ellipsis;
    }

    /// <summary>White space as a search result shows it: runs of spaces and line breaks become one space.</summary>
    internal static string Clean(string? text) =>
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>One social card as a network would show it: which text and image it takes, after the fallbacks.</summary>
/// <param name="Title">The card's title, fitted to the policy's character limit.</param>
/// <param name="Description">The card's description, fitted likewise.</param>
/// <param name="ImageId">The Storage file id of its image, or null for a card without one.</param>
/// <param name="TitleFrom">The key the title comes from (its own value, or the one it falls back to).</param>
/// <param name="DescriptionFrom">The key the description comes from.</param>
/// <param name="ImageFrom">The key the image comes from.</param>
public sealed record SocialCard(FittedText Title, FittedText Description, string? ImageId, string? TitleFrom, string? DescriptionFrom, string? ImageFrom);

/// <summary>
/// The social-card previews, with the renderer's fallbacks (checks.md, "Built-in rules"): the Open Graph title is
/// <c>ogTitle</c>, else the SEO title, else the headline; its description <c>ogDescription</c>, else the description; its
/// image <c>ogImage</c>, else the lead image. The X card falls back to the Open Graph card value by value.
/// </summary>
public static class SocialPreview
{
    public static SocialCard OpenGraph(Func<string, string?> value, PanelLimits limits)
    {
        var (title, titleFrom) = First(value, SeoKeys.OgTitle, SeoKeys.SeoTitle, SeoKeys.Headline);
        var (description, descriptionFrom) = First(value, SeoKeys.OgDescription, SeoKeys.Description);
        var (image, imageFrom) = First(value, SeoKeys.OgImage, SeoKeys.LeadImage);
        return new SocialCard(Fit(title, limits.OgTitleChars), Fit(description, limits.OgDescriptionChars), image, titleFrom, descriptionFrom, imageFrom);
    }

    public static SocialCard X(Func<string, string?> value, PanelLimits limits)
    {
        var og = OpenGraph(value, limits);
        var (title, titleFrom) = First(value, SeoKeys.XTitle);
        var (description, descriptionFrom) = First(value, SeoKeys.XDescription);
        var (image, imageFrom) = First(value, SeoKeys.XImage);
        return new SocialCard(
            Fit(title ?? og.Title.Full, limits.XTitleChars),
            Fit(description ?? og.Description.Full, limits.XDescriptionChars),
            image ?? og.ImageId,
            titleFrom ?? og.TitleFrom, descriptionFrom ?? og.DescriptionFrom, imageFrom ?? og.ImageFrom);
    }

    /// <summary>A text cut to <paramref name="maxChars"/> characters (as readers count them), at a word when one fits.</summary>
    public static FittedText Fit(string? text, int maxChars)
    {
        var full = SearchPreview.Clean(text);
        var size = TextMeasure.Characters(full);
        if (size <= maxChars || full.Length == 0) return new FittedText(full, full, size, maxChars);
        return new FittedText(full, SearchPreview.Cut(full, prefix => TextMeasure.Characters(prefix) <= maxChars), size, maxChars);
    }

    private static (string? Value, string? From) First(Func<string, string?> value, params string[] keys)
    {
        foreach (var key in keys)
            if (value(key) is { Length: > 0 } found && !string.IsNullOrWhiteSpace(found)) return (found, key);
        return (null, null);
    }
}
