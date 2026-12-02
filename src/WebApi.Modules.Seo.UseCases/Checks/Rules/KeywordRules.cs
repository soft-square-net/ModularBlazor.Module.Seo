using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules;

/// <summary>
/// <c>strong-match-missing</c> (design.md, "The check uses them"): a concept of the tenant that the page's text names in
/// the headline, or at least <c>minTimes</c> times in the body, isn't on the post ("<i>Cairo</i> appears 5 times but
/// isn't a keyword"). Concepts the editor dismissed on the post are not named. At most <see cref="MaxFindings"/>
/// findings, strongest first. When the tenant's concepts could not be looked up, nothing is found (the check notes it).
/// </summary>
public sealed class StrongMatchMissing : IPageRule
{
    public const int MaxFindings = 5;

    public string Key => PostChecker.StrongMatchRule;

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.Matches is not { Count: > 0 } matches) yield break;
        var minTimes = Math.Max(1, limits["minTimes"]);
        var values = PostText.ValuesOf(c.RootField);
        var found = 0;
        foreach (var m in matches)
        {
            if (c.Named.ContainsKey(m.Concept.Id) || c.Dismissed.Contains(m.Concept.Id)) continue;
            if (!m.Headline && m.Body < minTimes) continue;
            var value = values.FirstOrDefault(v => v.Fits == m.Fits) ?? values.FirstOrDefault(v => v.Fits == "keywords") ?? values.FirstOrDefault();
            var message = m.Body >= minTimes
                ? c.Say("“{0}” appears {1} times but isn't a keyword.", "«{0}» يرد {1} مرات لكنه ليس كلمة مفتاحية.", m.Text, m.Body)
                : c.Say("“{0}” is in the headline but isn't a keyword.", "«{0}» في العنوان لكنه ليس كلمة مفتاحية.", m.Text);
            yield return new(message,
                c.Say("Add {0} to the post's keywords, or dismiss the suggestion if it isn't what the post is about.",
                    "أضف {0} إلى الكلمات المفتاحية للمنشور، أو استبعد الاقتراح إن لم يكن المنشور عنه.", m.Concept.Name),
                value?.Key ?? "keywords",
                Measure: m.Body >= minTimes ? new CheckMeasureDto(m.Body, minTimes, LimitUnits.Times) : null);
            if (++found == MaxFindings) yield break;
        }
    }
}
