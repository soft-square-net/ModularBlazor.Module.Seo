namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The SEO values the panel edits, with what was last saved, so a save sends only what changed: the texts (SEO title,
/// description, the two social sets), the social images (Storage file ids), the canonical address and <c>noindex</c>.
/// </summary>
public sealed class SeoForm
{
    private readonly Dictionary<string, string?> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _images = new(StringComparer.Ordinal);
    private Dictionary<string, string?> _saved = new(StringComparer.Ordinal);

    public string? Canonical { get; set; }
    public bool Noindex { get; set; }

    public string? Text(string key) => _texts.GetValueOrDefault(key);
    public void SetText(string key, string? value) => _texts[key] = value;

    /// <summary>A social image's Storage file id.</summary>
    public string? Image(string key) => _images.GetValueOrDefault(key);
    public void SetImage(string key, string? id) => _images[key] = id;

    /// <summary>Whether a value differs from what was saved (texts compare trimmed; empty is the same as none).</summary>
    public bool Changed(string key) => Norm(Current(key)) != Norm(_saved.GetValueOrDefault(key));

    public bool IsDirty => SeoKeys.All.Any(Changed);

    /// <summary>The values now are what is saved.</summary>
    public void MarkSaved() => _saved = SeoKeys.All.ToDictionary(k => k, Current, StringComparer.Ordinal);

    /// <summary>Back to what was saved.</summary>
    public void Revert()
    {
        foreach (var key in SeoKeys.Texts) _texts[key] = _saved.GetValueOrDefault(key);
        foreach (var key in SeoKeys.Images) _images[key] = _saved.GetValueOrDefault(key);
        Canonical = _saved.GetValueOrDefault(SeoKeys.Canonical);
        Noindex = _saved.GetValueOrDefault(SeoKeys.Noindex) == "true";
    }

    private string? Current(string key) => key switch
    {
        SeoKeys.Canonical => Canonical,
        SeoKeys.Noindex => Noindex ? "true" : "false",
        _ when SeoKeys.Images.Contains(key) => Image(key),
        _ => Text(key)
    };

    private static string Norm(string? value) => value?.Trim() ?? "";
}
