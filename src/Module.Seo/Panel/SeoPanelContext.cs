using System.Globalization;
using System.Text.Json.Nodes;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The page-context keys (<c>IPageContext</c>) the SEO panel speaks when the shell mounts it for a host that does not
/// reference this module (docs/panel.md, "Hosting without a reference"). The ContentDesigner studio's keys are the
/// ones it defined for wave 4b (ContentDesigner PR #32, <c>Studio/SeoPanelHost.cs</c>); Content's are a proposal Content
/// has not taken up yet.
/// </summary>
public static class SeoPanelContext
{
    /// <summary>Host → panel: the open post's id (Content's key, which the studio sets).</summary>
    public const string Post = "content.post";

    // ---- The ContentDesigner studio ----

    /// <summary>Studio → panel: <c>{postId}:{n}</c> after every save that changes the page; a new value checks.</summary>
    public const string StudioSaved = "contentdesigner.saved";

    /// <summary>Studio → panel: the language the studio shows (BCP 47); none: the post's own language.</summary>
    public const string StudioCulture = "contentdesigner.culture";

    /// <summary>Studio → panel: <c>{postId}</c> while the studio has unsaved edits (the panel then does not save).</summary>
    public const string StudioUnsaved = "contentdesigner.unsaved";

    // ---- Content's post page (proposed) ----

    /// <summary>Host → panel: the post version open; a new value reads the post again and checks it.</summary>
    public const string Version = "content.post.version";

    /// <summary>Host → panel: the language shown; none: the original language.</summary>
    public const string Culture = "content.post.culture";

    /// <summary>Host → panel: <c>true</c> while the host has unsaved changes.</summary>
    public const string Dirty = "content.post.dirty";

    /// <summary>Host → panel: any new value checks now.</summary>
    public const string Check = "seo.check";

    // ---- Panel → host ----

    /// <summary>
    /// Panel → host: "go to" a finding's place, as JSON <c>{"postId":12,"content":"…","property":"headline","n":3}</c>
    /// (<c>content</c> and <c>property</c> optional; <c>n</c> differs per request). The host selects the place and clears the key.
    /// </summary>
    public const string GoTo = "seo.goto";

    /// <summary>Panel → host: the panel saved the SEO values; the post's new version (set and cleared at once).</summary>
    public const string Saved = "seo.saved";

    /// <summary>The value of <see cref="GoTo"/>.</summary>
    public static string GoToValue(string postId, SeoLocation location, int n)
    {
        var json = new JsonObject
        {
            ["postId"] = int.TryParse(postId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : postId
        };
        if (!string.IsNullOrEmpty(location.Content)) json["content"] = location.Content;
        if (!string.IsNullOrEmpty(location.Property)) json["property"] = location.Property;
        json["n"] = n;
        return json.ToJsonString();
    }
}
