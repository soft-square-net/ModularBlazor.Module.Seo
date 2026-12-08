namespace soft.square.net.WebApi.Modules.Seo.Core.Site;

/// <summary>
/// A manual redirect on the tenant's site (site-and-crawl.md; phase 3): an old address that answers 301 or 302 to a new
/// one, or 410 (gone). Site reads them all (<c>GET /api/seo/site/redirects.json</c>) and answers from its cache; Content's
/// address history answers the posts' own old addresses, so these are for everything else (old sections, pages of a
/// former site, campaign addresses). Edited on the Redirects page, with <c>seo.policy</c>.
/// </summary>
public sealed class Redirect : AggregateRoot<int>, ITenantOwned
{
    /// <summary>Indexed with the tenant id: under the engines' index key limits (see <c>IndexedPage.PathMaxLength</c>).</summary>
    public const int FromMaxLength = 600;
    public const int ToMaxLength = 2000;
    public const int NoteMaxLength = 500;

    private Redirect() { } // EF Core

    public Redirect(string from, string? to, int status, string? note, string savedBy, DateTimeOffset now)
    {
        From = RedirectPaths.From(from);
        Change(to, status, note, savedBy, now);
    }

    public string TenantId { get; set; } = "";

    /// <summary>The old address: a path on the site (<see cref="RedirectPaths.From"/>), with its query when it has one.</summary>
    public string From { get; private set; } = "";

    /// <summary>Where it goes: a path on the site or an http(s) address; null for 410.</summary>
    public string? To { get; private set; }

    /// <summary>301 (moved for good), 302 (for now) or 410 (gone, no new address).</summary>
    public int Status { get; private set; }

    /// <summary>Why it is there, for the editors.</summary>
    public string? Note { get; private set; }

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Change(string? to, int status, string? note, string savedBy, DateTimeOffset now)
    {
        if (!RedirectStatus.IsValid(status)) throw new DomainException(Texts.T("A redirect answers 301, 302 or 410, not {0}.", status));
        if (string.IsNullOrWhiteSpace(savedBy)) throw new DomainException(Texts.T("A redirect needs who saved it."));
        var target = status == RedirectStatus.Gone ? null : RedirectPaths.To(to);
        if (status != RedirectStatus.Gone && target is null) throw new DomainException(Texts.T("A 301 or 302 redirect needs where it goes."));
        if (target is not null && RedirectPaths.SitePath(target) == From) throw new DomainException(Texts.T("'{0}' can not redirect to itself.", From));
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text is { Length: > NoteMaxLength }) throw new DomainException(Texts.T("A redirect's note is at most {0} characters.", NoteMaxLength));
        To = target;
        Status = status;
        Note = text;
        UpdatedBy = savedBy;
        UpdatedAt = now;
    }
}

/// <summary>The answers a redirect can give.</summary>
public static class RedirectStatus
{
    public const int Moved = 301;
    public const int Found = 302;
    public const int Gone = 410;

    public static bool IsValid(int status) => status is Moved or Found or Gone;
}

/// <summary>How a redirect's addresses are written, so Site can compare them with the path it was asked for.</summary>
public static class RedirectPaths
{
    /// <summary>
    /// An old address as it is stored: a path on the site, its escapes decoded (<c>/أخبار</c>, not <c>/%D8%A3…</c>), no
    /// trailing <c>/</c>, and its query when it has one (<c>/article.php?id=5</c>), never a fragment. A full address on
    /// the site's host (<c>https://www.example.com/old</c>) keeps only its path and query. Not the site's root, which goes
    /// to the default language's home.
    /// </summary>
    public static string From(string? address)
    {
        var text = address?.Trim() ?? "";
        if (Uri.TryCreate(text, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https") text = absolute.PathAndQuery;
        if (!text.StartsWith('/') || text.StartsWith("//", StringComparison.Ordinal) || text.Contains('#') || text.Any(char.IsControl))
            throw new DomainException(Texts.T("'{0}' is not an address on the site (a path like /old-section, with its query if it has one).", address));
        var q = text.IndexOf('?');
        var (path, query) = q < 0 ? (text, "") : (text[..q], text[q..]);
        try { path = Uri.UnescapeDataString(path); } catch (UriFormatException) { }
        path = "/" + path.Trim().Trim('/');
        if (path == "/" && query.Length is 0 or 1) throw new DomainException(Texts.T("The site's root can not be redirected: it goes to the default language's home."));
        var result = query.Length <= 1 ? path : path + query;
        if (result.Length > Redirect.FromMaxLength) throw new DomainException(Texts.T("An old address is at most {0} characters.", Redirect.FromMaxLength));
        if (result.Any(char.IsWhiteSpace)) throw new DomainException(Texts.T("'{0}' holds a space; write it as %20.", address));
        return result;
    }

    /// <summary>
    /// A new address as it is stored: a path on the site (<c>/ar/news</c>, written as <see cref="From"/> writes one) or an
    /// http(s) address, trimmed; null when empty.
    /// </summary>
    public static string? To(string? address)
    {
        var text = address?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > Redirect.ToMaxLength) throw new DomainException(Texts.T("A new address is at most {0} characters.", Redirect.ToMaxLength));
        if (Uri.TryCreate(text, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https") return text;
        if (!text.StartsWith('/') || text.StartsWith("//", StringComparison.Ordinal) || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new DomainException(Texts.T("'{0}' is neither a path on the site (/new-section) nor an http(s) address.", address));
        // A path is written like an old address (decoded, no trailing '/'), so chains are found; the root stays '/'.
        return text.Split('?')[0].Trim('/').Length == 0 && !text.Contains('?') ? "/" : From(text);
    }

    /// <summary>The path of a new address when it is on the site (for chains), else null.</summary>
    public static string? SitePath(string? to)
    {
        if (to is null || !to.StartsWith('/')) return null;
        try { return From(to); } catch (DomainException) { return null; }
    }
}
