namespace soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;

/// <summary>
/// A published post as Module.Seo last saw it (from Content's publish events): what the link graph, related posts and
/// cornerstones need of it, and nothing of its text. One row per post; its pages, concepts and links are rows of their
/// own (<see cref="IndexedPage"/>, <see cref="IndexedConcept"/>, <see cref="PostLink"/>), keyed by Content's post id.
/// </summary>
public sealed class IndexedPost : EntityBase<int>, ITenantOwned
{
    public const int PublicIdMaxLength = 64;
    public const int KindMaxLength = 128;
    public const int SectionMaxLength = 128;
    public const int TitleMaxLength = 500;

    private IndexedPost() { } // EF Core

    public IndexedPost(int postId, string publicId)
    {
        if (postId <= 0) throw new DomainException(Texts.T("A post id is a positive number."));
        if (string.IsNullOrWhiteSpace(publicId) || publicId.Length > PublicIdMaxLength) throw new DomainException(Texts.T("A post needs its public id."));
        PostId = postId;
        PublicId = publicId.Trim();
    }

    public string TenantId { get; set; } = "";

    /// <summary>Content's id of the post.</summary>
    public int PostId { get; private set; }

    /// <summary>The post's permanent public id.</summary>
    public string PublicId { get; private set; } = "";

    public string PostKind { get; private set; } = "";

    /// <summary>The published title in the post's own language (each page keeps its language's).</summary>
    public string Title { get; private set; } = "";

    /// <summary>The post's section: its primary category.</summary>
    public string? Section { get; private set; }

    /// <summary>The post's version this row describes; an event for an older one is dropped.</summary>
    public int Version { get; private set; }

    public DateTimeOffset PublishedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The post's own <c>cornerstone</c> SEO value, as published.</summary>
    public bool CornerstoneValue { get; private set; }

    /// <summary>When Module.Seo last read the post's pages.</summary>
    public DateTimeOffset IndexedAt { get; private set; }

    /// <summary>Whether an event of <paramref name="version"/> is newer than what is kept (equal: read again).</summary>
    public bool Accepts(int version) => version >= Version;

    public void Update(int version, string postKind, string title, string? section, DateTimeOffset publishedAt, DateTimeOffset updatedAt,
        bool cornerstoneValue, DateTimeOffset now)
    {
        Version = version;
        PostKind = Cut(postKind, KindMaxLength);
        Title = Cut(title, TitleMaxLength);
        Section = string.IsNullOrWhiteSpace(section) ? null : Cut(section, SectionMaxLength);
        PublishedAt = publishedAt;
        UpdatedAt = updatedAt;
        CornerstoneValue = cornerstoneValue;
        IndexedAt = now;
    }

    internal static string Cut(string? text, int max)
    {
        var t = (text ?? "").Trim();
        return t.Length <= max ? t : t[..max];
    }
}

/// <summary>One language's page of a published post: its address and its title in that language.</summary>
public sealed class IndexedPage : EntityBase<int>, ITenantOwned
{
    public const int CultureMaxLength = 35;
    /// <summary>
    /// Paths are indexed with the tenant id, so they stay under the engines' index key limits (MySQL's 3072 bytes in
    /// utf8mb4, SQL Server's 1700 bytes).
    /// </summary>
    public const int PathMaxLength = 600;

    private IndexedPage() { } // EF Core

    public IndexedPage(int postId, string culture, string path, string title)
    {
        PostId = postId;
        Culture = IndexedPost.Cut(culture, CultureMaxLength).ToLowerInvariant();
        Path = LinkPaths.Normalize(path) ?? throw new DomainException(Texts.T("'{0}' is not a page address.", path));
        if (Path.Length > PathMaxLength) throw new DomainException(Texts.T("A page address is at most {0} characters.", PathMaxLength));
        Title = IndexedPost.Cut(title, IndexedPost.TitleMaxLength);
    }

    public string TenantId { get; set; } = "";
    public int PostId { get; private set; }

    /// <summary>The page's language (lower case); empty for a post whose address has none.</summary>
    public string Culture { get; private set; } = "";

    /// <summary>The page's path as Content gives it (<see cref="LinkPaths.Normalize"/>): no host, no language subfolder.</summary>
    public string Path { get; private set; } = "";

    public string Title { get; private set; } = "";
}

/// <summary>A concept a published post names, and how (<c>keywords</c>, <c>about</c>, <c>mentions</c>, or the value's key).</summary>
public sealed class IndexedConcept : EntityBase<int>, ITenantOwned
{
    public const int ConceptIdMaxLength = 64;
    public const int FromMaxLength = 64;

    private IndexedConcept() { } // EF Core

    public IndexedConcept(int postId, string conceptId, string? from)
    {
        PostId = postId;
        ConceptId = IndexedPost.Cut(conceptId, ConceptIdMaxLength);
        From = string.IsNullOrWhiteSpace(from) ? null : IndexedPost.Cut(from, FromMaxLength);
    }

    public string TenantId { get; set; } = "";
    public int PostId { get; private set; }
    public string ConceptId { get; private set; } = "";
    public string? From { get; private set; }
}
