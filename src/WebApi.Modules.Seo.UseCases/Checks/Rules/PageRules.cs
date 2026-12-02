using soft.square.net.WebApi.Modules.Seo.Core.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules;

/// <summary>
/// <c>body-min-words</c>: the body has at least <c>words</c> words (thin content; the policy sets the minimum per post
/// kind, and 0 turns it off for a kind). Counted on the rendered page, white space only, so Arabic clitics stay in their word.
/// </summary>
public sealed class BodyMinWords : IPageRule
{
    public string Key => "body-min-words";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        var minimum = limits["words"];
        var words = c.Page.BodyWords;
        if (minimum <= 0 || words >= minimum) yield break;
        yield return new(c.Say("The body has {0} words; posts of this kind need at least {1}.", "في المتن {0} كلمة؛ تحتاج منشورات هذا النوع إلى {1} كلمة على الأقل.", words, minimum),
            c.Say("Add to the story, or choose the post kind that fits it.", "أضف إلى القصة، أو اختر نوع المنشور المناسب لها."), "body",
            Measure: new(words, minimum, LimitUnits.Words));
    }
}

/// <summary><c>subheading-gap</c>: no more than <c>words</c> words of body pass without a subheading or a new section.</summary>
public sealed class SubheadingGap : IPageRule
{
    public string Key => "subheading-gap";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        var limit = limits["words"];
        if (limit <= 0) yield break;
        var stretch = 0;
        BodyPiece? first = null;
        foreach (var piece in c.Page.Body.Append(new BodyPiece(true, "", 0)))
        {
            if (!piece.IsBreak)
            {
                first ??= piece;
                stretch += piece.Words;
                continue;
            }
            if (stretch > limit)
                yield return new(c.Say("{0} words pass without a subheading, from \"{1}\".", "تمر {0} كلمة بلا عنوان فرعي، بدءًا من «{1}».", stretch,
                        TextMeasure.FirstWords(first!.Text)),
                    c.Say("Add a subheading or a section.", "أضف عنوانًا فرعيًا أو قسمًا."), "body", Measure: new(stretch, limit, LimitUnits.Words));
            stretch = 0;
            first = null;
        }
    }
}

/// <summary><c>paragraph-length</c>: no paragraph runs over <c>words</c> words.</summary>
public sealed class ParagraphLength : IPageRule
{
    public string Key => "paragraph-length";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        var limit = limits["words"];
        if (limit <= 0) yield break;
        foreach (var paragraph in c.Page.Body.Where(p => !p.IsBreak && p.Words > limit))
            yield return new(c.Say("A paragraph has {0} words: \"{1}\".", "في فقرة {0} كلمة: «{1}».", paragraph.Words, TextMeasure.FirstWords(paragraph.Text)),
                c.Say("Split it.", "قسّمها."), "body", Measure: new(paragraph.Words, limit, LimitUnits.Words));
    }
}

/// <summary>
/// <c>heading-structure</c>: the rendered page has exactly one <c>&lt;h1&gt;</c> and no skipped heading levels (an
/// <c>h4</c> right after an <c>h2</c>). The renderer makes the title the only <c>h1</c> and takes levels from the outline,
/// so this finds displays and posts that defeat it (no headline, headings typed into rich text).
/// </summary>
public sealed class HeadingStructure : IPageRule
{
    public string Key => "heading-structure";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        var headings = c.Page.Headings;
        var h1 = headings.Count(h => h.Level == 1);
        if (h1 == 0)
            yield return new(c.Say("The page has no <h1>.", "ليس في الصفحة <h1>."),
                c.Say("Write a headline: the page shows it as its <h1>.", "اكتب عنوانًا: تعرضه الصفحة بوصفه <h1>."), c.HeadlineKey,
                Measure: new(0, 1, "headings"));
        else if (h1 > 1)
            yield return new(c.Say("The page has {0} <h1> headings; it should have one.", "في الصفحة {0} من عناوين <h1>؛ ينبغي أن يكون واحدًا.", h1),
                c.Say("Make the other headings subheadings.", "اجعل العناوين الأخرى عناوين فرعية."), "body", Measure: new(h1, 1, "headings"));

        var previous = 1;
        foreach (var heading in headings.Skip(headings.Count > 0 && headings[0].Level == 1 ? 1 : 0))
        {
            if (heading.Level > previous + 1)
            {
                yield return new(c.Say("The heading \"{0}\" is an <h{1}> after an <h{2}>: a level is skipped.",
                        "العنوان «{0}» من مستوى <h{1}> بعد <h{2}>: تُخطّي مستوى.", TextMeasure.FirstWords(heading.Text), heading.Level, previous),
                    c.Say("Use the next level down, or put it in a section.", "استخدم المستوى التالي، أو ضعه في قسم."), "body");
                yield break; // one is enough to find the place; the rest usually follow from it
            }
            previous = heading.Level;
        }
    }
}

/// <summary><c>slug-length</c>: the slug of this language has at most <c>maxChars</c> characters (200 stays Content's hard limit).</summary>
public sealed class SlugLength : IPageRule
{
    public string Key => "slug-length";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        // A kind whose address ends with the public id (dated news) shows no slug: its length does not matter.
        if (!c.Post.AddressUsesSlug || c.Post.Slug is not { Length: > 0 } slug) yield break;
        var length = TextMeasure.Characters(Uri.UnescapeDataString(slug));
        if (length <= limits["maxChars"]) yield break;
        yield return new(c.Say("The slug has {0} characters; aim for {1} or fewer.", "في المعرّف {0} حرفًا؛ اجعله {1} حرفًا أو أقل.", length, limits["maxChars"]),
            c.Say("Keep the words that say what the post is about.", "أبقِ الكلمات التي تقول موضوع المنشور."), "slug",
            Measure: new(length, limits["maxChars"], LimitUnits.Characters));
    }
}
