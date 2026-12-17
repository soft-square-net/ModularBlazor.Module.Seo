using soft.square.net.WebApi.Modules.Seo.Core.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules;

/// <summary>
/// A social card as the network sees it (page-rules.md, "Description and social cards"): each of its title, description
/// and image is the set's own value, else the value it falls back to, and <c>*Property</c> says which value that was.
/// </summary>
public sealed record SocialCard(string? Title, string TitleProperty, string? Description, string DescriptionProperty, string? Image, string ImageProperty)
{
    /// <summary>Which of the title, description and image come from the post kind's defaults (W9 P2).</summary>
    public (bool Title, bool Description, bool Image) FromDefault { get; init; }

    /// <summary>
    /// Open Graph: <c>ogTitle</c>, <c>ogDescription</c>, <c>ogImage</c>, else the kind's share defaults, else the SEO title
    /// (or headline), the description and the lead image (then the kind's fallback image). With DynamicFields' resolved
    /// values (<see cref="CheckContext.Resolved"/>), the card is exactly what the page's head says.
    /// </summary>
    public static SocialCard OpenGraph(CheckContext c)
    {
        if (c.Resolved is { } r)
            return new(r.ShareTitle.Value, r.ShareTitle.Property, r.ShareDescription.Value, r.ShareDescription.Property, r.Image.Value, r.Image.Property)
            {
                FromDefault = (r.ShareTitle.IsDefault || (r.ShareTitle.Property == "seoTitle" && c.DefaultTitle is not null),
                    r.ShareDescription.IsDefault || (r.ShareDescription.Property == "description" && c.DefaultDescription is not null),
                    r.Image.IsDefault)
            };
        var seoTitle = c.Text("seoTitle") is not null ? "seoTitle" : c.HeadlineKey;
        var lead = c.LeadImage?.Key ?? "image";
        return new(
            c.Text("ogTitle") ?? c.Text(seoTitle), c.Text("ogTitle") is not null ? "ogTitle" : seoTitle,
            c.Text("ogDescription") ?? c.Text("description"), c.Text("ogDescription") is not null ? "ogDescription" : "description",
            c.Id("ogImage") ?? c.Id(lead), c.Id("ogImage") is not null ? "ogImage" : lead);
    }

    /// <summary>X: <c>xTitle</c>, <c>xDescription</c>, <c>xImage</c>, else the Open Graph card.</summary>
    public static SocialCard X(CheckContext c)
    {
        var og = OpenGraph(c);
        return new(
            c.Text("xTitle") ?? og.Title, c.Text("xTitle") is not null ? "xTitle" : og.TitleProperty,
            c.Text("xDescription") ?? og.Description, c.Text("xDescription") is not null ? "xDescription" : og.DescriptionProperty,
            c.Id("xImage") ?? og.Image, c.Id("xImage") is not null ? "xImage" : og.ImageProperty)
        {
            FromDefault = (c.Text("xTitle") is null && og.FromDefault.Title, c.Text("xDescription") is null && og.FromDefault.Description,
                c.Id("xImage") is null && og.FromDefault.Image)
        };
    }
}

/// <summary>
/// The two social card rules: the card has an image at least <c>minImageWidth</c> wide, and its title and description
/// are no longer than <c>maxTitleChars</c> and <c>maxDescriptionChars</c>. A missing title or description is left to
/// <c>headline-required</c> and <c>description-required</c>, which the card falls back to.
/// </summary>
public abstract class SocialCardRule : IPageRule
{
    public abstract string Key { get; }

    protected abstract SocialCard Card(CheckContext c);

    /// <summary>The network's name, in English and Arabic.</summary>
    protected abstract (string English, string Arabic) Name { get; }

    /// <summary>The set's own image value, where a missing image is fixed.</summary>
    protected abstract string ImageKey { get; }

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        var card = Card(c);
        var (en, ar) = Name;
        if (card.Image is null)
            yield return new(c.Say("The {0} card has no image.", "ليس لبطاقة {0} صورة.", c.ArabicMessages ? ar : en),
                c.Say("Choose a lead image or the card's own image.", "اختر صورة رئيسية أو صورة خاصة بالبطاقة."), ImageKey);
        else if (c.Sources.Images?.GetValueOrDefault(card.Image) is not { Width: > 0 } info)
            c.Notes.Add($"Storage gave no size for the image {card.Image}; the width of the {en} card's image was not measured.");
        else if (info.Width < limits["minImageWidth"])
            yield return new(c.Say("The {0} card's image is {1} px wide; it needs {2} px.", "عرض صورة بطاقة {0} {1} بكسل؛ تحتاج إلى {2} بكسل.",
                    c.ArabicMessages ? ar : en, info.Width, limits["minImageWidth"]),
                card.FromDefault.Image
                    ? c.Say("Choose a larger image for the card, or a larger fallback image for the kind in DynamicFields.",
                        "اختر صورة أكبر للبطاقة، أو صورة احتياطية أكبر للنوع في DynamicFields.")
                    : c.Say("Choose a larger image for the card.", "اختر صورة أكبر للبطاقة."), card.ImageProperty,
                Measure: new(info.Width, limits["minImageWidth"], LimitUnits.Pixels));

        if (card.Title is { } title && TextMeasure.Characters(title) is var t && t > limits["maxTitleChars"])
            yield return new(c.Say("The {0} card's title has {1} characters; it shows about {2}.", "في عنوان بطاقة {0} {1} حرفًا؛ تعرض نحو {2}.",
                    c.ArabicMessages ? ar : en, t, limits["maxTitleChars"]),
                card.FromDefault.Title
                    ? c.Say("Write a shorter title for the card, or shorten the kind's default in DynamicFields.",
                        "اكتب عنوانًا أقصر للبطاقة، أو اختصر القالب الافتراضي للنوع في DynamicFields.")
                    : c.Say("Write a shorter title for the card.", "اكتب عنوانًا أقصر للبطاقة."), card.TitleProperty,
                Measure: new(t, limits["maxTitleChars"], LimitUnits.Characters));

        if (card.Description is { } description && TextMeasure.Characters(description) is var d && d > limits["maxDescriptionChars"])
            yield return new(c.Say("The {0} card's description has {1} characters; it shows about {2}.", "في وصف بطاقة {0} {1} حرفًا؛ تعرض نحو {2}.",
                    c.ArabicMessages ? ar : en, d, limits["maxDescriptionChars"]),
                card.FromDefault.Description
                    ? c.Say("Write a shorter description for the card, or shorten the kind's default in DynamicFields.",
                        "اكتب وصفًا أقصر للبطاقة، أو اختصر القالب الافتراضي للنوع في DynamicFields.")
                    : c.Say("Write a shorter description for the card.", "اكتب وصفًا أقصر للبطاقة."), card.DescriptionProperty,
                Measure: new(d, limits["maxDescriptionChars"], LimitUnits.Characters));
    }
}

/// <summary><c>og-set</c>: the Open Graph card (Facebook, LinkedIn, WhatsApp, Telegram).</summary>
public sealed class OpenGraphSet : SocialCardRule
{
    public override string Key => "og-set";
    protected override SocialCard Card(CheckContext c) => SocialCard.OpenGraph(c);
    protected override (string English, string Arabic) Name => ("Open Graph", "Open Graph");
    protected override string ImageKey => "ogImage";
}

/// <summary><c>x-set</c>: the X card.</summary>
public sealed class XSet : SocialCardRule
{
    public override string Key => "x-set";
    protected override SocialCard Card(CheckContext c) => SocialCard.X(c);
    protected override (string English, string Arabic) Name => ("X", "X");
    protected override string ImageKey => "xImage";
}

/// <summary>
/// <c>translation-complete</c>: a translation has its own headline, description and slug, and translates the social card
/// texts the original has (page-rules.md, "Translations"). Run on translations only: the original language's own values
/// are the other rules' business.
/// </summary>
public sealed class TranslationComplete : IPageRule
{
    public string Key => "translation-complete";

    private static readonly string[] SocialKeys = ["seoTitle", "ogTitle", "ogDescription", "xTitle", "xDescription"];

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.Post.IsOriginal) yield break;
        var translated = c.Post.TranslatedRootKeys;
        string Missing(string key) => c.Say("The {0} translation has no {1} of its own: readers get the original's.",
            "ليس لترجمة {0} {1} خاص بها: يرى القراء ما في الأصل.", c.Culture, Label(c, key));

        foreach (var key in new[] { c.HeadlineKey, "description" }.Concat(SocialKeys))
        {
            if (c.OriginalText(key) is null || !c.TakesText(key)) continue; // nothing to translate: empty, hidden or calculated
            if (translated.Contains(key) && c.Text(key) is not null) continue;
            yield return new(Missing(key), c.Say("Translate it.", "ترجمه."), key);
        }
        if (c.Post.Slug is null && c.Post.AddressUsesSlug) // an address with the public id has one for every language
            yield return new(c.Say("The {0} translation has no slug of its own.", "ليس لترجمة {0} معرّف خاص بها.", c.Culture),
                c.Say("Give it a slug in its language.", "أعطها معرّفًا بلغتها."), "slug");
    }

    private static string Label(CheckContext c, string key) => key switch
    {
        "description" => c.Say("description", "وصف"),
        "seoTitle" => c.Say("SEO title", "عنوان SEO"),
        "ogTitle" => c.Say("Open Graph title", "عنوان Open Graph"),
        "ogDescription" => c.Say("Open Graph description", "وصف Open Graph"),
        "xTitle" => c.Say("X title", "عنوان X"),
        "xDescription" => c.Say("X description", "وصف X"),
        _ => c.Say("headline", "عنوان")
    };
}
