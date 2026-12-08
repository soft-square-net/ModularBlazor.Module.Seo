namespace soft.square.net.WebApi.Modules.Seo.Core.Suggestions;

/// <summary>
/// A post's keyword suggestions as the sources last answered them (design.md, "Data": <c>suggestions</c>): one row per
/// post, language and language of the reasons, for the post version they were made for. <see cref="Answers"/> keeps
/// every source's own answer (JSON), so the merge runs again on every read: a dismissal, a concept added to the post or
/// an AI answer asked later changes the list without asking the cheap sources again. A newer version replaces the row.
/// </summary>
public sealed class StoredSuggestions : EntityBase<int>, ITenantOwned
{
    public const int CultureMaxLength = 35;
    public const int LanguageMaxLength = 8;

    private StoredSuggestions() { } // EF Core

    public StoredSuggestions(int postId, string culture, string language)
    {
        if (postId <= 0) throw new DomainException(Texts.T("A post id is a positive number."));
        if (string.IsNullOrWhiteSpace(culture) || culture.Trim().Length > CultureMaxLength) throw new DomainException(Texts.T("Suggestions are for one language of a post."));
        PostId = postId;
        Culture = culture.Trim().ToLowerInvariant();
        Language = string.IsNullOrWhiteSpace(language) ? "en" : language.Trim().ToLowerInvariant()[..Math.Min(language.Trim().Length, LanguageMaxLength)];
    }

    public string TenantId { get; set; } = "";

    /// <summary>Content's id of the post.</summary>
    public int PostId { get; private set; }

    /// <summary>The post's language the suggestions are for (lower case).</summary>
    public string Culture { get; private set; } = "";

    /// <summary>The language the reasons are written in (<c>en</c>, <c>ar</c>): the editor's.</summary>
    public string Language { get; private set; } = "en";

    /// <summary>The post version the answers are for.</summary>
    public int Version { get; private set; }

    /// <summary>Every source's answer (JSON): its key, whether it answered, its suggestions or why not.</summary>
    public string Answers { get; private set; } = "[]";

    public DateTimeOffset ComputedAt { get; private set; }

    /// <summary>The cheap sources answered again for <paramref name="version"/>: their answers replace what was kept.</summary>
    public void Replace(int version, string answers, DateTimeOffset at)
    {
        Version = version;
        Answers = answers;
        ComputedAt = at;
    }
}

/// <summary>
/// A suggestion the editor dismissed on one post (design.md, "Merging and ranking"): it is not suggested again on that
/// post, in any language or version, until the dismissal is undone. A concept by its id, a new name by its name.
/// </summary>
public sealed class DismissedSuggestion : EntityBase<int>, ITenantOwned
{
    public const int KeyMaxLength = 200;
    public const string NamePrefix = "name:";

    private DismissedSuggestion() { } // EF Core

    public DismissedSuggestion(int postId, string key, string by, DateTimeOffset at)
    {
        if (postId <= 0) throw new DomainException(Texts.T("A post id is a positive number."));
        if (string.IsNullOrWhiteSpace(key) || key.Length > KeyMaxLength) throw new DomainException(Texts.T("Name the concept or the name to dismiss (at most {0} characters).", KeyMaxLength));
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException(Texts.T("A dismissal needs who dismissed it."));
        PostId = postId;
        Key = key;
        DismissedBy = by;
        DismissedAt = at;
    }

    public string TenantId { get; set; } = "";
    public int PostId { get; private set; }

    /// <summary>The concept's id, or <see cref="NamePrefix"/> and a new name as <see cref="KeyOfName"/> writes it.</summary>
    public string Key { get; private set; } = "";

    public string DismissedBy { get; private set; } = "";
    public DateTimeOffset DismissedAt { get; private set; }

    /// <summary>The key of a new name: lower case, spaces as one, so "New  Capital" and "new capital" are one.</summary>
    public static string KeyOfName(string name) =>
        NamePrefix + string.Join(' ', name.Trim().ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
