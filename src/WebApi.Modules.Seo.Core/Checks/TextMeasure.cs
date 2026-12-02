using System.Globalization;

// The SEO panel (Module.Seo, the client module) compiles this file too, so the panel's previews measure exactly as the
// rules do; there it is in the client's namespace.
#if SEO_CLIENT
namespace soft.square.net.Module.Seo.Measuring;
#else
namespace soft.square.net.WebApi.Modules.Seo.Core.Checks;
#endif

/// <summary>
/// Measures text the way a search result shows it (page-rules.md, "Title" and "Description"): in pixels at Google's
/// result font, Arial, so a limit in pixels is fair to Arabic and English alike. Titles are measured at
/// <see cref="TitleFontPixels"/>, descriptions at <see cref="DescriptionFontPixels"/>.
/// <para>
/// Latin text uses Arial's advance widths. <b>Arabic is measured separately</b>, as it is drawn: a letter joined to the
/// next one takes its joined (medial) width, a letter at the end of a word or before a letter that does not join takes
/// its isolated width. Marks (harakat) take no width. Characters the tables do not know (other scripts, emoji) count as
/// <see cref="UnknownEm"/> of an em, a wide guess, so a title in an unknown script is never measured too short.
/// </para>
/// </summary>
public static class TextMeasure
{
    public const double TitleFontPixels = 20;
    public const double DescriptionFontPixels = 13;
    public const double UnknownEm = 0.6;

    /// <summary>The width of <paramref name="text"/> in pixels at <paramref name="fontPixels"/>, rounded up.</summary>
    public static int Pixels(string? text, double fontPixels)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var thousandths = 0L;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (IsZeroWidth(c)) continue;
            if (GlyphWidths.Arabic.TryGetValue(c, out var arabic))
                thousandths += JoinsNext(c, text, i) ? arabic.Joined : arabic.Isolated;
            else if (GlyphWidths.Latin.TryGetValue(c, out var latin))
                thousandths += latin;
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                thousandths += (long)(UnknownEm * 1000 * 1.5); // an emoji or a rare character: wide
                i++;
            }
            else
                thousandths += char.IsWhiteSpace(c) ? GlyphWidths.Latin[' '] : (long)(UnknownEm * 1000);
        }
        return (int)Math.Ceiling(thousandths * fontPixels / 1000.0);
    }

    /// <summary>The width of a title in a search result.</summary>
    public static int TitlePixels(string? text) => Pixels(text, TitleFontPixels);

    /// <summary>The width of a description in a search result (all its lines together).</summary>
    public static int DescriptionPixels(string? text) => Pixels(text, DescriptionFontPixels);

    /// <summary>
    /// The number of characters a reader sees: user-perceived characters (a letter with its marks, an emoji), not UTF-16
    /// code units.
    /// </summary>
    public static int Characters(string? text) => string.IsNullOrEmpty(text) ? 0 : new StringInfo(text).LengthInTextElements;

    /// <summary>
    /// The words of a text: split on white space only (page-rules.md, "Body"), so the Arabic clitics و، ال، ب stay part of
    /// their word. A run of punctuation alone (a dash between words) is not a word.
    /// </summary>
    public static int Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var count = 0;
        var inWord = false;
        var hasLetter = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                if (inWord && hasLetter) count++;
                inWord = hasLetter = false;
                continue;
            }
            inWord = true;
            if (char.IsLetterOrDigit(c)) hasLetter = true;
        }
        if (inWord && hasLetter) count++;
        return count;
    }

    /// <summary>The first <paramref name="count"/> words of a text, to point at a paragraph in a message.</summary>
    public static string FirstWords(string? text, int count = 6)
    {
        var words = (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= count ? string.Join(' ', words) : string.Join(' ', words.Take(count)) + " …";
    }

    /// <summary>Text in Arabic script (the Arabic blocks), for messages and for measuring.</summary>
    public static bool IsArabic(char c) => c is >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ﭐ' and <= '﷿' or >= 'ﹰ' and <= '﻿';

    // Harakat and Quranic marks, tatweel aside; joiners and direction marks.
    private static bool IsZeroWidth(char c) =>
        c is >= 'ً' and <= 'ٟ' or 'ٰ' or >= 'ۖ' and <= 'ۭ' or '​' or '‌' or '‍' or '‎' or '‏'
            or '؜' or '﻿' or '­';

    /// <summary>Letters that never join the letter after them (alef and its forms, dal, thal, ra, zain, waw, ta marbuta, hamza).</summary>
    private static bool JoinsOnlyBefore(char c) =>
        c is 'ء' or 'آ' or 'أ' or 'ؤ' or 'إ' or 'ا' or 'ة' or 'د' or 'ذ' or 'ر'
            or 'ز' or 'و' or 'ى';

    private static bool JoinsNext(char c, string text, int i)
    {
        if (JoinsOnlyBefore(c) || c is < 'ء' or > 'ي') return false;
        // The next letter, past any marks.
        for (var j = i + 1; j < text.Length; j++)
        {
            var next = text[j];
            if (IsZeroWidth(next) && next != '‌') continue;
            return next is >= 'ء' and <= 'ي' or 'ـ' && next != 'ء';
        }
        return false;
    }
}
