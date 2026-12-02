namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The page-context keys (<c>IPageContext</c>) the SEO panel speaks when the shell mounts it for a host that does not
/// reference this module: the ContentDesigner studio's dock (<c>[assembly: DockPanel]</c>) and Content's post page
/// (<c>[assembly: ContextPanel]</c>). docs/panel.md, "Hosting without a reference".
/// <para>
/// The host sets the first four; the panel reads them and follows their changes. The panel announces "go to" and its saves
/// on the last two: it sets the key and clears it at once, so a host reads it in its <c>IPageContext.Changed</c> handler
/// (and ignores the clear, when the key is gone).
/// </para>
/// </summary>
public static class SeoPanelContext
{
    /// <summary>Host → panel: the open post's id (Content's key, which the studio already sets).</summary>
    public const string Post = "content.post";

    /// <summary>Host → panel: the post version the host has open; a new value (the host saved) reads the post again and checks it.</summary>
    public const string Version = "content.post.version";

    /// <summary>Host → panel: the language shown (<c>ar</c>, <c>en-GB</c>); none: the original language.</summary>
    public const string Culture = "content.post.culture";

    /// <summary>Host → panel: <c>true</c> while the host has unsaved changes (the panel then does not save).</summary>
    public const string Dirty = "content.post.dirty";

    /// <summary>Host → panel: any new value asks for a check now (a host whose save does not change the version).</summary>
    public const string Check = "seo.check";

    /// <summary>Panel → host: "go to" a result's place, as <c>property</c> or <c>{content node id}/{property}</c>.</summary>
    public const string GoTo = "seo.goto";

    /// <summary>Panel → host: the panel saved the SEO values; the value is the post's new version. Read the post again.</summary>
    public const string Saved = "seo.saved";
}
