using System.Text.Json.Nodes;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// A post's values as the panel's previews show them, in the language shown: what is typed in the form, else what the
/// language inherits, and where the kind's value rules decide a value, theirs (a value its "show when" rule hides is
/// empty, a calculated one is computed). Worked out once, for one render. Only the previews and the placeholders read
/// from here: the form holds the stored values, so a save never takes a hidden value out.
/// </summary>
public sealed class PreviewValues
{
    private static readonly IReadOnlyDictionary<string, JsonNode?> None = new Dictionary<string, JsonNode?>();

    private readonly PostInLanguage _view;
    private readonly SeoForm _form;
    private readonly IReadOnlyDictionary<string, JsonNode?> _decided;

    /// <param name="view">The post in the language shown.</param>
    /// <param name="form">The panel's values now.</param>
    /// <param name="rules">The kind's value rules; null: it has none, or they could not be read.</param>
    public PreviewValues(PostInLanguage view, SeoForm form, PanelRules? rules)
    {
        _view = view;
        _form = form;
        _decided = rules?.Decide(view.ValuesWith(form)) ?? None;
        // A kind's title value that the rules decide is the only title: the post's own title, which Content keeps in step
        // with the headline, does not stand in for a hidden one.
        Headline = rules is not null && _decided.TryGetValue(rules.TitleKey, out var title)
            ? PanelPost.TextOf(title)
            : Text(SeoKeys.Headline) ?? Text(SeoKeys.Name) ?? view.Post.Title;
    }

    /// <summary>The headline: the <c>headline</c> value, else <c>name</c>, else the post's title; null when the rules leave none.</summary>
    public string? Headline { get; }

    /// <summary>A value as readers would get it with the form's values now: a text, or an image's file id.</summary>
    public string? Value(string key)
    {
        if (key == SeoKeys.Headline) return Headline;
        var image = SeoKeys.Images.Contains(key);
        if (_decided.TryGetValue(key, out var decided)) return image || key == SeoKeys.LeadImage ? PanelPost.IdOf(decided) : PanelPost.TextOf(decided);
        if (image) return _form.Image(key);
        if (key == SeoKeys.LeadImage) return _view.ImageId(key);
        if (SeoKeys.Texts.Contains(key))
            return _form.Text(key) is { } text && !string.IsNullOrWhiteSpace(text) ? text : _view.InheritedText(key);
        return _view.Text(key);
    }

    /// <summary>What readers get for a text the form leaves empty (the input's placeholder), or null.</summary>
    public string? Inherited(string key) => _decided.TryGetValue(key, out var decided) ? PanelPost.TextOf(decided) : _view.InheritedText(key);

    private string? Text(string key) => _decided.TryGetValue(key, out var decided) ? PanelPost.TextOf(decided) : _view.Text(key);
}
