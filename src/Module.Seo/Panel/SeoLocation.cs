namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// Where a check result is (its <c>where</c>): a value's key, and the node id of the nested content (a block) that holds
/// it, or none for the post itself. "Go to" hands it to the host as text, so a host needs no reference to this module:
/// <c>property</c> for the post's own values, <c>{content}/{property}</c> in a nested content (node ids hold no '/').
/// </summary>
/// <param name="Property">The value's key (<c>headline</c>, <c>imageAlt</c>, <c>body</c>); null when the result names none.</param>
/// <param name="Content">The nested content's node id, or null for the post itself.</param>
public sealed record SeoLocation(string? Property, string? Content = null)
{
    /// <summary>The text form handed to the host.</summary>
    public override string ToString() =>
        string.IsNullOrEmpty(Content) ? Property ?? "" : $"{Content}/{Property}";

    /// <summary>Reads the text form back (null for an empty text).</summary>
    public static SeoLocation? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var slash = text.LastIndexOf('/');
        if (slash < 0) return new SeoLocation(text);
        var property = text[(slash + 1)..];
        return new SeoLocation(property.Length == 0 ? null : property, text[..slash]);
    }

    /// <summary>A value of the post itself that the panel shows (it moves focus there itself).</summary>
    public bool IsInPanel => string.IsNullOrEmpty(Content) && SeoKeys.IsPanelValue(Property);
}
