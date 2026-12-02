using System.Globalization;

namespace soft.square.net.Seo.Linking;

/// <summary>
/// Finds every whole-word occurrence of many concepts' labels in plain text, matched exactly as the keyword linker
/// matches them (<see cref="TextFold"/> and <see cref="LabelForms"/>: case, Arabic marks and letter forms ignored, the
/// Arabic proclitics, the longest label first, no suffix stripped). The keyword suggestions (Module.Seo's text match and
/// the "a strong match left out" rule) count with it, so a suggestion's "3 times in the body" is what the linker would
/// find.
/// <para>
/// Built once for a set of labels (a tenant's concepts) and used for many texts. The forms are kept by their first
/// character, so a text is read once whatever the number of labels.
/// </para>
/// </summary>
internal sealed class LabelIndex
{
    private readonly Dictionary<char, List<LabelForm>> _byFirst = [];
    private readonly TextInfo _casing;

    /// <param name="labels">Each label with the number of its concept (the caller's); a label may be in any language.</param>
    /// <param name="culture">The text's language (its casing rules).</param>
    public LabelIndex(IEnumerable<(int Concept, string Label)> labels, string? culture)
    {
        _casing = Culture(culture).TextInfo;
        var folded = labels.Where(l => !string.IsNullOrWhiteSpace(l.Label)).Select(l => (l.Concept, TextFold.Label(l.Label, _casing))).ToList();
        foreach (var form in LabelForms.Build(folded))
        {
            if (!_byFirst.TryGetValue(form.Text[0], out var list)) _byFirst[form.Text[0]] = list = [];
            list.Add(form); // Build sorts longest label first; each bucket keeps that order
        }
    }

    /// <summary>The number of written forms (labels and their Arabic forms).</summary>
    public int Forms => _byFirst.Values.Sum(l => l.Count);

    /// <summary>
    /// The occurrences in <paramref name="text"/>, in reading order: the concept, and the words as written. Matches do
    /// not overlap: where two labels start at the same word, the longer one takes the words.
    /// </summary>
    public IEnumerable<(int Concept, string Text)> Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || _byFirst.Count == 0) yield break;
        var (folded, sources) = TextFold.Fold(text, _casing);
        var i = 0;
        while (i < folded.Length)
        {
            var previous = i == 0 ? ' ' : folded[i - 1];
            if (folded[i] == ' ' || TextFold.IsWordChar(previous) || FormAt(folded, i) is not { } form)
            {
                i++;
                continue;
            }
            var end = i + form.Text.Length;
            yield return (form.Concept, text[sources[i]..sources[end]]);
            i = end;
        }
    }

    private LabelForm? FormAt(string text, int i)
    {
        if (!_byFirst.TryGetValue(text[i], out var forms)) return null;
        foreach (var form in forms)
        {
            if (text.Length - i < form.Text.Length) continue;
            if (string.CompareOrdinal(text, i, form.Text, 0, form.Text.Length) != 0) continue;
            var end = i + form.Text.Length;
            if (end < text.Length && TextFold.IsWordChar(text[end]) && TextFold.IsWordChar(form.Text[^1])) continue;
            return form;
        }
        return null;
    }

    private static CultureInfo Culture(string? culture)
    {
        try { return string.IsNullOrWhiteSpace(culture) ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture.Trim()); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }
}
