using System.Globalization;
using System.Text;

namespace soft.square.net.Seo.Linking;

/// <summary>
/// How text and labels are compared: both are folded the same way, so a label matches however the body spells it.
/// <list type="bullet">
/// <item>case is ignored (the culture's lower case, one character for one);</item>
/// <item>runs of white space (including no-break spaces) are one space;</item>
/// <item>Arabic short vowels and other marks (tashkeel), the tatweel, and zero-width joiners are ignored;</item>
/// <item>Arabic letters that are often written for each other are one: the alef forms (أ إ آ ٱ → ا), alef maqsura and
/// ya (ى → ي), ta marbuta and ha (ة → ه), and the Persian ya and kaf.</item>
/// </list>
/// </summary>
internal static class TextFold
{
    /// <summary>The folded text, and for each folded character the index of its source character (plus one for the end).</summary>
    public static (string Text, int[] Sources) Fold(string text, TextInfo casing)
    {
        var folded = new StringBuilder(text.Length);
        var sources = new List<int>(text.Length + 1);
        var lastWasSpace = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (IsIgnored(c)) continue;
            if (char.IsWhiteSpace(c))
            {
                if (lastWasSpace) continue;
                folded.Append(' ');
                sources.Add(i);
                lastWasSpace = true;
                continue;
            }
            lastWasSpace = false;
            folded.Append(Letter(casing.ToLower(c)));
            sources.Add(i);
        }
        sources.Add(text.Length);
        return (folded.ToString(), [.. sources]);
    }

    /// <summary>A label folded like the text, without the spaces around it.</summary>
    public static string Label(string label, TextInfo casing) => Fold(label.Trim(), casing).Text.Trim();

    private static bool IsIgnored(char c) =>
        c is 'ـ' // tatweel
            or '­' // soft hyphen
            or '​' or '‌' or '‍' or '‎' or '‏' or '⁠' or '﻿' // zero-width and direction marks
        || c is >= 'ً' and <= 'ٟ' // tashkeel
        || c is 'ٰ' // superscript alef
        || c is >= 'ؐ' and <= 'ؚ'
        || c is >= 'ۖ' and <= 'ۭ';

    private static char Letter(char c) => c switch
    {
        'أ' or 'إ' or 'آ' or 'ٱ' => 'ا', // أ إ آ ٱ → ا
        'ى' or 'ی' => 'ي', // ى, Persian ی → ي
        'ة' => 'ه', // ة → ه
        'ک' => 'ك', // Persian ک → ك
        '’' or '‘' => '\'',
        _ => c
    };

    /// <summary>A letter, digit or combining mark: what a whole word may not be next to.</summary>
    public static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c) || c == '_'
        || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    public static bool IsArabic(char c) => c is >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ࢠ' and <= 'ࣿ';
}

/// <summary>
/// One way a concept's label can be written as a whole word: the label itself, or (Arabic) the label after the
/// proclitics written joined to it. <see cref="Prefix"/> characters come first in the word; the link wraps the whole
/// word, proclitic included, so no join between Arabic letters is broken.
/// </summary>
internal sealed record LabelForm(string Text, int Prefix, int Concept, int LabelLength);

/// <summary>
/// The forms of every concept's labels, longest label first. Arabic labels also match after the proclitics written
/// joined to the next word (design question in the PR):
/// <list type="bullet">
/// <item><c>و</c> and <c>ف</c> (and, so), <c>ب</c> (in, with), <c>ك</c> (like), <c>ل</c> (for), and the pairs
/// <c>وب وك ول فب فك فل</c>;</item>
/// <item>with a label that has the article <c>ال</c>, <c>ل</c> takes its alef: <c>القاهرة</c> also matches
/// <c>للقاهرة</c>, <c>وللقاهرة</c> and <c>فللقاهرة</c>;</item>
/// <item>a label without the article also matches with it (<c>اقتصاد</c> → <c>الاقتصاد</c>, <c>بالاقتصاد</c>,
/// <c>للاقتصاد</c>);</item>
/// <item>only labels of three letters or more take a proclitic, so a short label is not found inside another word
/// (<c>حر</c> is not in <c>بحر</c>).</item>
/// </list>
/// Suffixes are never stripped: <c>مصر</c> does not match <c>مصري</c>.
/// </summary>
internal static class LabelForms
{
    private const string Article = "ال"; // ال
    private const int MinProcliticLabel = 3;

    private static readonly string[] Proclitics =
        ["", "و", "ف", "ب", "ك", "ل", "وب", "وك", "ول", "فب", "فك", "فل"];

    // Before a word with the article: ل is not written before it (ل + ال → لل, handled below).
    private static readonly string[] BeforeArticle =
        ["", "و", "ف", "ب", "ك", "وب", "وك", "فب", "فك"];

    // ل + ال: the alef is dropped. With و or ف before it.
    private static readonly string[] Lil = ["لل", "ولل", "فلل"];

    public static List<LabelForm> Build(IReadOnlyList<(int Concept, string Label)> labels)
    {
        var forms = new List<LabelForm>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (concept, label) in labels)
        {
            if (label.Length < 2) continue;
            foreach (var form in FormsOf(label))
            {
                // The first concept to claim a written form has it (two concepts with the same label: the first one).
                if (seen.Add(form.Text)) forms.Add(form with { Concept = concept });
            }
        }
        // Longest label first; for one label, the form with the longer proclitic first (it is the only one that can
        // end where it ends, but trying it first keeps the order stable).
        forms.Sort((a, b) => b.LabelLength != a.LabelLength ? b.LabelLength.CompareTo(a.LabelLength) : b.Prefix.CompareTo(a.Prefix));
        return forms;
    }

    private static IEnumerable<LabelForm> FormsOf(string label)
    {
        yield return new LabelForm(label, 0, 0, label.Length);
        if (!TextFold.IsArabic(label[0]) || Letters(label) < MinProcliticLabel) yield break;

        if (label.StartsWith(Article, StringComparison.Ordinal) && label.Length > Article.Length)
        {
            foreach (var p in BeforeArticle.Skip(1)) yield return new LabelForm(p + label, p.Length, 0, label.Length);
            var stem = label[Article.Length..];
            foreach (var p in Lil) yield return new LabelForm(p + stem, p.Length, 0, label.Length);
        }
        else
        {
            foreach (var p in Proclitics.Skip(1)) yield return new LabelForm(p + label, p.Length, 0, label.Length);
            foreach (var p in BeforeArticle) yield return new LabelForm(p + Article + label, p.Length + Article.Length, 0, label.Length);
            foreach (var p in Lil) yield return new LabelForm(p + label, p.Length, 0, label.Length);
        }
    }

    private static int Letters(string label) => label.Count(char.IsLetter);
}
