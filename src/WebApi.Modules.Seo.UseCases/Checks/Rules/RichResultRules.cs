namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules;

/// <summary>
/// <c>rich-result-complete</c>: one finding per property Google requires for the kind's rich result that the post's
/// JSON-LD lacks. The requirements and the answer are DynamicFields' (<see cref="IRichResultSource"/>): recommended
/// properties are not reported, and a kind without a rich result has nothing to say.
/// </summary>
public sealed class RichResultComplete : IPageRule
{
    public string Key => PostChecker.RichResultRule;

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.RichResult is not { Feature: { } feature } result) yield break;
        foreach (var gap in result.Missing.Where(m => m.Required))
            yield return new(
                c.Say("The {0} rich result needs \"{1}\", which the post does not have.",
                    "النتيجة الغنية {0} تتطلب \"{1}\"، وهي غير موجودة في المنشور.", feature, gap.Property),
                gap.ValueKey is null
                    ? c.Say("The post kind has no value for it: add one with the schema.org property \"{0}\".",
                        "ليس لنوع المنشور قيمة لها: أضف قيمة بخاصية schema.org \"{0}\".", gap.Property)
                    : c.Say("Fill in \"{0}\".", "املأ \"{0}\".", gap.ValueLabel ?? gap.ValueKey),
                gap.ValueKey);
    }
}
