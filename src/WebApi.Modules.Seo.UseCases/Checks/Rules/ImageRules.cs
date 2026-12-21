using System.Text.RegularExpressions;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.WebApi.Modules.Seo.Core.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules;

/// <summary>An image a post shows: where it is, its file, Storage's information and its alternative text.</summary>
/// <param name="Content">The block's node id; null for the post's own lead image.</param>
/// <param name="Property">The image value's key.</param>
/// <param name="AltProperty">The value its alternative text is written in, when the field has one.</param>
public sealed record PostImage(string? Content, string Property, string FileId, RenderImage? Info, string Alt, string? AltProperty, string? Caption);

/// <summary>Finding the images of a checked post: the lead image, and every image of its blocks.</summary>
public static partial class PostImages
{
    /// <summary>The lead image, when the post has one (its alternative text: the post's <c>imageAlt</c> value only).</summary>
    public static PostImage? Lead(CheckContext c)
    {
        if (c.LeadImage is not { } lead || c.Id(lead.Key) is not { } id) return null;
        var altKey = c.RootField.Property(lead.Key + "Alt")?.Key ?? lead.Key + "Alt";
        return new PostImage(null, lead.Key, id, c.Sources.Images?.GetValueOrDefault(id), c.Text(altKey) ?? "", altKey, null);
    }

    /// <summary>
    /// The images of the post's blocks, in order: every file value Storage knows as an image, or any file value of an image
    /// field (<c>ImageObject</c>) when Storage did not answer. Their alternative text is what the page shows: the block's
    /// own (<c>alt</c>, <c>{key}Alt</c>), else Storage's. A video's or a recording's poster is not one of them
    /// (<see cref="IsPoster"/>).
    /// </summary>
    public static IEnumerable<PostImage> InBlocks(CheckContext c)
    {
        foreach (var node in Walk(c.Tree.Children ?? [], 1))
        {
            if (c.Catalog.Field(node.Field, node.FieldVersion) is not { } field) continue;
            foreach (var p in field.Properties.Where(p => p.Kind == PropertyKind.Asset && !IsPoster(field, p)))
            {
                if (CheckContext.IdOf(node.Content, p.Key) is not { } id) continue;
                var info = c.Sources.Images?.GetValueOrDefault(id);
                if (info is null && !field.SchemaType.EndsWith("ImageObject", StringComparison.Ordinal)) continue;
                var own = ImageAlt.Of(field, node.Content, p);
                var altProperty = field.Property(p.Key + "Alt")?.Key ?? field.Property("alt")?.Key;
                yield return new PostImage(node.NodeId, p.Key, id, info, own ?? info?.Alt ?? "", altProperty,
                    CheckContext.TextOf(node.Content, "caption"));
            }
        }
    }

    /// <summary>
    /// The <c>thumbnailUrl</c> of a <c>VideoObject</c> or an <c>AudioObject</c>: the player's poster and the JSON-LD's
    /// thumbnail. The page does not show it as an image, so it has no alternative text; the player is named by its title.
    /// </summary>
    private static bool IsPoster(RenderField field, RenderProperty p) =>
        p.SchemaProperty == "thumbnailUrl"
        && (field.SchemaType.EndsWith("VideoObject", StringComparison.Ordinal) || field.SchemaType.EndsWith("AudioObject", StringComparison.Ordinal));

    private static IEnumerable<RenderContent> Walk(IEnumerable<RenderContent> nodes, int depth)
    {
        if (depth > 12) yield break;
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Walk(node.Children ?? [], depth + 1)) yield return child;
        }
    }

    /// <summary>Alternative text that is only a file name (<c>IMG_2041.jpg</c>, <c>cairo-metro-4</c> when that is the file's name).</summary>
    public static bool IsFileName(string alt, PostImage image)
    {
        var plain = alt.Trim();
        if (FileName().IsMatch(plain)) return true;
        static string Words(string s) => string.Join(' ', s.Split(['-', '_', ' ', '.'], StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        return Words(plain) == Words(image.FileId) || (image.Info?.Slug is { Length: > 0 } slug && Words(plain) == Words(slug));
    }

    /// <summary>Alternative text that starts by saying it is an image (screen readers say so already).</summary>
    public static bool SaysImage(string alt) => ImagePrefix().IsMatch(alt.Trim());

    public static bool SameText(string a, string b) =>
        string.Equals(string.Join(' ', a.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', '。', '۔'),
            string.Join(' ', b.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', '。', '۔'), StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^[\w\-. ]+\.(jpe?g|png|gif|webp|avif|svg|heic|tiff?|bmp)$", RegexOptions.IgnoreCase)]
    private static partial Regex FileName();

    [GeneratedRegex(@"^((an?\s+)?(image|picture|photo|photograph|pic)\s+(of|showing)\b|صور[ةه](\s|:|$))", RegexOptions.IgnoreCase)]
    private static partial Regex ImagePrefix();
}

/// <summary><c>lead-image-alt</c>: a lead image has alternative text in the post's <c>imageAlt</c> value (never the headline).</summary>
public sealed class LeadImageAlt : IPageRule
{
    public string Key => "lead-image-alt";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (PostImages.Lead(c) is not { Alt.Length: 0 } lead) yield break;
        yield return new(c.Say("The lead image has no alternative text.", "ليس للصورة الرئيسية نص بديل."),
            c.Say("Describe the image for readers who cannot see it.", "صِف الصورة لمن لا يراها."), lead.AltProperty);
    }
}

/// <summary><c>image-alt</c>: every image of the post's blocks has alternative text (a video's poster needs none).</summary>
public sealed class ImageAltRequired : IPageRule
{
    public string Key => "image-alt";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits) =>
        PostImages.InBlocks(c).Where(i => i.Alt.Trim().Length == 0).Select(i => new RuleFinding(
            c.Say("This image has no alternative text.", "ليس لهذه الصورة نص بديل."),
            c.Say("Add alternative text in the image block.", "أضف نصًا بديلًا في كتلة الصورة."), i.AltProperty ?? i.Property, i.Content));
}

/// <summary>
/// <c>image-alt-quality</c>: alternative text that is the file name, is longer than <c>maxChars</c>, starts with
/// "image of" / "صورة", or repeats the caption word for word. One finding per image and problem.
/// </summary>
public sealed class ImageAltQuality : IPageRule
{
    public string Key => "image-alt-quality";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        var images = PostImages.Lead(c) is { } lead ? PostImages.InBlocks(c).Prepend(lead) : PostImages.InBlocks(c);
        foreach (var image in images.Where(i => i.Alt.Trim().Length > 0))
        {
            var where = image.AltProperty ?? image.Property;
            if (PostImages.IsFileName(image.Alt, image))
                yield return new(c.Say("The alternative text is the file's name.", "النص البديل هو اسم الملف."),
                    c.Say("Describe what the image shows.", "صِف ما تعرضه الصورة."), where, image.Content);
            var length = TextMeasure.Characters(image.Alt);
            if (length > limits["maxChars"])
                yield return new(c.Say("The alternative text has {0} characters; screen readers read about {1}.",
                        "في النص البديل {0} حرفًا؛ تقرأ قارئات الشاشة نحو {1}.", length, limits["maxChars"]),
                    c.Say("Shorten it; put the rest in the caption.", "اختصره، وضع الباقي في التعليق."), where, image.Content,
                    new(length, limits["maxChars"], LimitUnits.Characters));
            if (PostImages.SaysImage(image.Alt))
                yield return new(c.Say("The alternative text starts by saying it is an image.", "يبدأ النص البديل بأنه صورة."),
                    c.Say("Leave out \"image of\": screen readers say it already.", "احذف «صورة»: تقولها قارئات الشاشة."), where, image.Content);
            if (image.Caption is { } caption && PostImages.SameText(image.Alt, caption))
                yield return new(c.Say("The alternative text repeats the caption.", "النص البديل يكرر التعليق."),
                    c.Say("Describe what the image shows; the caption says the rest.", "صِف ما تعرضه الصورة؛ والتعليق يقول الباقي."), where, image.Content);
        }
    }
}

/// <summary>Shared by the two lead image width rules: the lead image's width, or a note when Storage gave none.</summary>
public abstract class LeadImageWidthRule : IPageRule
{
    public abstract string Key { get; }

    protected abstract RuleFinding Finding(CheckContext c, PostImage lead, int width, int limit);

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (PostImages.Lead(c) is not { } lead) yield break;
        if (lead.Info is not { Width: > 0 } info)
        {
            c.Notes.Add($"Storage gave no size for the lead image {lead.FileId}; {Key} was not measured.");
            yield break;
        }
        if (info.Width < limits["minWidth"]) yield return Finding(c, lead, info.Width, limits["minWidth"]);
    }
}

/// <summary><c>lead-image-min-width</c>: the lead image is at least <c>minWidth</c> wide (Google's minimum, 696 px).</summary>
public sealed class LeadImageMinWidth : LeadImageWidthRule
{
    public override string Key => "lead-image-min-width";

    protected override RuleFinding Finding(CheckContext c, PostImage lead, int width, int limit) =>
        new(c.Say("The lead image is {0} px wide; Google needs at least {1} px.", "عرض الصورة الرئيسية {0} بكسل؛ يحتاج Google إلى {1} بكسل على الأقل.", width, limit),
            c.Say("Choose a larger image.", "اختر صورة أكبر."), lead.Property, Measure: new(width, limit, LimitUnits.Pixels));
}

/// <summary><c>lead-image-width</c>: the lead image is at least <c>minWidth</c> wide (large previews: Discover, social cards).</summary>
public sealed class LeadImageWidth : LeadImageWidthRule
{
    public override string Key => "lead-image-width";

    protected override RuleFinding Finding(CheckContext c, PostImage lead, int width, int limit) =>
        new(c.Say("The lead image is {0} px wide; large previews need {1} px.", "عرض الصورة الرئيسية {0} بكسل؛ تحتاج المعاينات الكبيرة إلى {1} بكسل.", width, limit),
            c.Say("Choose a larger image for Discover and social cards.", "اختر صورة أكبر لـDiscover وبطاقات المشاركة."), lead.Property,
            Measure: new(width, limit, LimitUnits.Pixels));
}

/// <summary><c>lead-image-required</c>: a post whose kind has a lead image has one.</summary>
public sealed class LeadImageRequired : IPageRule
{
    public string Key => "lead-image-required";

    public IEnumerable<RuleFinding> Check(CheckContext c, IReadOnlyDictionary<string, int> limits)
    {
        if (c.LeadImage is not { } lead || c.Id(lead.Key) is not null) yield break;
        yield return new(c.Say("The post has no lead image.", "ليس للمنشور صورة رئيسية."),
            c.Say("Choose a lead image: search results, Discover and social cards show it.", "اختر صورة رئيسية: تعرضها نتائج البحث وDiscover وبطاقات المشاركة."),
            lead.Key);
    }
}
