namespace soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;

/// <summary>
/// One link of the link graph (design.md, "Data": <c>links</c>): a link on a published post's page, in one language,
/// to another post, a page of the site (a tag page) or an address elsewhere; its anchor text; whether it is internal and
/// whether the keyword linker added it; when it was found and, later (phase 4), checked.
/// </summary>
public sealed class PostLink : EntityBase<int>, ITenantOwned
{
    public const int HrefMaxLength = 2000;
    public const int AnchorMaxLength = 500;
    public const int RelMaxLength = 100;
    public const int StatusMaxLength = 32;

    /// <summary>The target post was taken down (its page answers "gone").</summary>
    public const string Gone = "gone";

    private PostLink() { } // EF Core

    public PostLink(int postId, string culture, string href, string? path, string anchor, bool keyword, string? conceptId, string? rel,
        DateTimeOffset foundAt)
    {
        PostId = postId;
        Culture = IndexedPost.Cut(culture, IndexedPage.CultureMaxLength).ToLowerInvariant();
        Href = IndexedPost.Cut(href, HrefMaxLength);
        Path = path is null ? null : IndexedPost.Cut(path, IndexedPage.PathMaxLength); // a longer one reaches no page: cut, still internal
        Anchor = IndexedPost.Cut(anchor, AnchorMaxLength);
        Keyword = keyword;
        ConceptId = string.IsNullOrWhiteSpace(conceptId) ? null : IndexedPost.Cut(conceptId, IndexedConcept.ConceptIdMaxLength);
        Rel = string.IsNullOrWhiteSpace(rel) ? null : IndexedPost.Cut(rel, RelMaxLength);
        FoundAt = foundAt;
    }

    public string TenantId { get; set; } = "";

    /// <summary>The post whose page has the link.</summary>
    public int PostId { get; private set; }

    /// <summary>The page's language.</summary>
    public string Culture { get; private set; } = "";

    /// <summary>The link as written.</summary>
    public string Href { get; private set; } = "";

    /// <summary>For a link to the site itself: its path (<see cref="LinkPaths.Normalize"/>); null for a link elsewhere.</summary>
    public string? Path { get; private set; }

    public bool Internal => Path is not null;

    /// <summary>The post it links to, when <see cref="Path"/> is a published post's page.</summary>
    public int? TargetPostId { get; private set; }

    /// <summary>The words it wraps.</summary>
    public string Anchor { get; private set; } = "";

    /// <summary>Added by the keyword linker (<c>class="keyword-link"</c>), for <see cref="ConceptId"/>.</summary>
    public bool Keyword { get; private set; }

    public string? ConceptId { get; private set; }
    public string? Rel { get; private set; }

    public DateTimeOffset FoundAt { get; private set; }

    /// <summary>When the link was last checked (broken links, phase 4); null: not yet.</summary>
    public DateTimeOffset? LastChecked { get; private set; }

    /// <summary>What the last check found (<see cref="Gone"/> when the target post was taken down); null: fine or not checked.</summary>
    public string? Status { get; private set; }

    public void PointTo(int? postId)
    {
        TargetPostId = postId;
        Status = null;
    }

    public void TargetGone(DateTimeOffset at)
    {
        Status = Gone;
        LastChecked = at;
    }
}

/// <summary>
/// A cornerstone post (operations.md, "Cornerstone posts"): the main post about its concepts, which other posts about
/// them should link to and link suggestions offer first. Kept per tenant, one row per post. Marked by an editor in
/// Module.Seo (<see cref="FromEditor"/>), or by the post's own <c>cornerstone</c> value when it is published
/// (<see cref="FromPost"/>); turning the value off unmarks only what the value marked.
/// </summary>
public sealed class Cornerstone : EntityBase<int>, ITenantOwned
{
    public const string FromEditor = "editor";
    public const string FromPost = "post";
    public const int NoteMaxLength = 500;

    private Cornerstone() { } // EF Core

    public Cornerstone(int postId, string source, string markedBy, DateTimeOffset at, string? note = null)
    {
        if (postId <= 0) throw new DomainException(Texts.T("A post id is a positive number."));
        if (source is not (FromEditor or FromPost)) throw new DomainException(Texts.T("A cornerstone is marked by an editor or by the post."));
        if (string.IsNullOrWhiteSpace(markedBy)) throw new DomainException(Texts.T("A cornerstone needs who marked it."));
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text is { Length: > NoteMaxLength }) throw new DomainException(Texts.T("The note is at most {0} characters.", NoteMaxLength));
        PostId = postId;
        Source = source;
        MarkedBy = markedBy;
        MarkedAt = at;
        Note = text;
    }

    public string TenantId { get; set; } = "";
    public int PostId { get; private set; }

    /// <summary><see cref="FromEditor"/> or <see cref="FromPost"/>.</summary>
    public string Source { get; private set; } = FromEditor;

    public string MarkedBy { get; private set; } = "";
    public DateTimeOffset MarkedAt { get; private set; }
    public string? Note { get; private set; }

    /// <summary>An editor marks a post the value had marked: it stays marked when the value is turned off.</summary>
    public void MarkByEditor(string by, DateTimeOffset at, string? note)
    {
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text is { Length: > NoteMaxLength }) throw new DomainException(Texts.T("The note is at most {0} characters.", NoteMaxLength));
        Source = FromEditor;
        MarkedBy = by;
        MarkedAt = at;
        Note = text;
    }
}

/// <summary>
/// The paths links are compared by. A link to the site is reduced to its path: no scheme or host (relative links and
/// links to one of the site's hosts), no query or fragment, decoded, no trailing slash. No language subfolder is added or
/// removed: Content's addresses have none yet (the site adds it in phase 3).
/// </summary>
public static class LinkPaths
{
    /// <summary>The path of a link or address on the site, or null for one elsewhere (or not a page: <c>mailto:</c>, <c>#top</c>).</summary>
    public static string? Normalize(string? href, IReadOnlyCollection<string>? siteHosts = null)
    {
        if (string.IsNullOrWhiteSpace(href)) return null;
        var h = href.Trim();
        if (h.StartsWith('#')) return null;
        string path;
        if (h.StartsWith("//", StringComparison.Ordinal)) h = "https:" + h;
        if (Uri.TryCreate(h, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https")
        {
            if (siteHosts is null || !siteHosts.Any(s => HostMatches(absolute.Host, s))) return null;
            path = absolute.AbsolutePath;
        }
        else if (h.StartsWith('/'))
        {
            path = h.Split('?', '#')[0];
        }
        else return null; // mailto:, tel:, javascript:, a path relative to the page (none of the renderer's)

        try { path = Uri.UnescapeDataString(path); } catch (UriFormatException) { }
        path = "/" + path.Trim().Trim('/');
        return path;
    }

    private static bool HostMatches(string host, string site)
    {
        var s = site.Trim().ToLowerInvariant();
        if (s.Contains("://", StringComparison.Ordinal) && Uri.TryCreate(s, UriKind.Absolute, out var u)) s = u.Host;
        s = s.Split('/', ':')[0];
        var h = host.ToLowerInvariant();
        return h == s || h == "www." + s || "www." + h == s;
    }
}
