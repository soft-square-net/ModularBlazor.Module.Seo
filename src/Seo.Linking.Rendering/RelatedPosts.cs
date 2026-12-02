using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace soft.square.net.Seo.Linking.Rendering;

/// <summary>
/// Which related posts to list for a post (<c>GET /api/seo/related</c>): the post itself (left out of the list), its
/// concepts and section, the posts its editors pinned (first, in their order) and hid (never), how many, and the language.
/// </summary>
public sealed record RelatedPostsQuery(
    string? PostId,
    IReadOnlyList<string> Concepts,
    IReadOnlyList<string> Pinned,
    IReadOnlyList<string> Hidden,
    string? Section = null,
    int Limit = RelatedPostsQuery.DefaultLimit,
    string? Culture = null)
{
    public const int DefaultLimit = 5;
    public const int MaxLimit = 20;

    /// <summary>The query string of <c>GET /api/seo/related</c> (without the <c>?</c>).</summary>
    public string ToQueryString()
    {
        var q = new StringBuilder();
        void Add(string name, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            if (q.Length > 0) q.Append('&');
            q.Append(name).Append('=').Append(Uri.EscapeDataString(value));
        }
        Add("post", PostId);
        foreach (var c in Concepts) Add("concept", c);
        foreach (var p in Pinned) Add("pinned", p);
        foreach (var h in Hidden) Add("hidden", h);
        Add("section", Section);
        Add("limit", Limit.ToString(CultureInfo.InvariantCulture));
        Add("culture", Culture);
        return q.ToString();
    }
}

/// <summary>
/// A related post: its ids, headline, page address (as Content serves it; the site adds the language subfolder), when it
/// was published, whether an editor pinned it, and the concepts it shares with the post.
/// </summary>
public sealed record RelatedPost(
    string PostId,
    string? PublicId,
    string Title,
    string? Url,
    DateTimeOffset? PublishedAt,
    bool Pinned,
    IReadOnlyList<string> SharedConcepts);

/// <summary>Where <c>seo.related</c> gets its posts: Module.Seo's API (<see cref="HttpRelatedPostSource"/>), or its own data in process.</summary>
public interface IRelatedPostSource
{
    /// <summary>The related posts, best first; empty when there are none or the source did not answer (a page never fails for it).</summary>
    Task<IReadOnlyList<RelatedPost>> RelatedAsync(RelatedPostsQuery query, CancellationToken ct);
}

/// <summary>
/// Module.Seo's <c>GET /api/seo/related</c> through a named HttpClient the host configures (base address of the gateway,
/// the tenant header; the route is anonymous, as it lists only published posts).
/// </summary>
public sealed class HttpRelatedPostSource(IHttpClientFactory clients, string clientName) : IRelatedPostSource
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<RelatedPost>> RelatedAsync(RelatedPostsQuery query, CancellationToken ct)
    {
        try
        {
            var http = clients.CreateClient(clientName);
            using var response = await http.GetAsync("api/seo/related?" + query.ToQueryString(), ct);
            if (!response.IsSuccessStatusCode) return [];
            return await response.Content.ReadFromJsonAsync<List<RelatedPost>>(Json, ct) ?? [];
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return [];
        }
    }
}
