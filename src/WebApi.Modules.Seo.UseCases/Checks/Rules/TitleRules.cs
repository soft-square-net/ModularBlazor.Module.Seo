using soft.square.net.WebApi.Modules.Seo.Core.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules;

/// <summary><c>headline-required</c>: the post has a headline (its kind's title value).</summary>
public sealed class HeadlineRequired : IPageRule
{
    public string Key => "headline-required";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.Text(c.HeadlineKey) is not null) yield break;
        yield return new(c.Say("The post has no headline.", "ليس للمنشور عنوان."),
            c.Say("Write a headline.", "اكتب عنوانًا."), c.HeadlineKey);
    }
}

/// <summary>
/// <c>title-width</c>: the page title (the SEO title, else the headline; the site name does not count) is no wider than
/// <c>maxPixels</c> at Google's result font (<see cref="TextMeasure.TitlePixels"/>; Arabic with its joined letters).
/// </summary>
public sealed class TitleWidth : IPageRule
{
    public string Key => "title-width";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        var property = c.Text("seoTitle") is not null ? "seoTitle" : c.HeadlineKey;
        if (c.Text(property) is not { } title) yield break;
        var width = TextMeasure.TitlePixels(title);
        if (width <= limits["maxPixels"]) yield break;
        yield return new(
            c.Say("The title is {0} px wide; search results show about {1} px, so it will be cut.",
                "عرض العنوان {0} بكسل؛ تعرض نتائج البحث نحو {1} بكسل، فسيُقطع.", width, limits["maxPixels"]),
            property == "seoTitle"
                ? c.Say("Shorten the SEO title.", "اختصر عنوان SEO.")
                : c.Say("Shorten the headline, or write a shorter SEO title.", "اختصر العنوان، أو اكتب عنوان SEO أقصر."),
            property, Measure: new(width, limits["maxPixels"], LimitUnits.Pixels));
    }
}

/// <summary><c>news-headline-length</c>: the headline has at most <c>maxChars</c> characters (Google News).</summary>
public sealed class NewsHeadlineLength : IPageRule
{
    public string Key => "news-headline-length";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.Text(c.HeadlineKey) is not { } headline) yield break;
        var length = TextMeasure.Characters(headline);
        if (length <= limits["maxChars"]) yield break;
        yield return new(
            c.Say("The headline has {0} characters; Google News shows {1}.", "في العنوان {0} حرفًا؛ تعرض أخبار Google {1}.", length, limits["maxChars"]),
            c.Say("Shorten the headline.", "اختصر العنوان."), c.HeadlineKey, Measure: new(length, limits["maxChars"], LimitUnits.Characters));
    }
}

/// <summary><c>description-required</c>: the post has a meta description (never filled in silently from the summary).</summary>
public sealed class DescriptionRequired : IPageRule
{
    public string Key => "description-required";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.Text("description") is not null) yield break;
        yield return new(c.Say("The post has no description.", "ليس للمنشور وصف."),
            c.Say("Write the description search results show under the title.", "اكتب الوصف الذي تعرضه نتائج البحث تحت العنوان."), "description");
    }
}

/// <summary>
/// <c>description-length</c>: the description has <c>minChars</c> to <c>maxChars</c> characters and is no wider than
/// <c>maxPixels</c> at the result font (<see cref="TextMeasure.DescriptionPixels"/>). One finding: the first limit broken.
/// </summary>
public sealed class DescriptionLength : IPageRule
{
    public string Key => "description-length";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.Text("description") is not { } description) yield break;
        var length = TextMeasure.Characters(description);
        var width = TextMeasure.DescriptionPixels(description);
        if (length < limits["minChars"])
            yield return new(
                c.Say("The description has {0} characters; aim for at least {1}.", "في الوصف {0} حرفًا؛ اجعله {1} حرفًا على الأقل.", length, limits["minChars"]),
                c.Say("Say more about the post in the description.", "قل في الوصف المزيد عن المنشور."), "description",
                Measure: new(length, limits["minChars"], LimitUnits.Characters));
        else if (length > limits["maxChars"])
            yield return new(
                c.Say("The description has {0} characters; aim for {1} or fewer.", "في الوصف {0} حرفًا؛ اجعله {1} حرفًا أو أقل.", length, limits["maxChars"]),
                c.Say("Shorten the description.", "اختصر الوصف."), "description", Measure: new(length, limits["maxChars"], LimitUnits.Characters));
        else if (width > limits["maxPixels"])
            yield return new(
                c.Say("The description is {0} px wide; search results show about {1} px, so it will be cut.",
                    "عرض الوصف {0} بكسل؛ تعرض نتائج البحث نحو {1} بكسل، فسيُقطع.", width, limits["maxPixels"]),
                c.Say("Shorten the description.", "اختصر الوصف."), "description", Measure: new(width, limits["maxPixels"], LimitUnits.Pixels));
    }
}
