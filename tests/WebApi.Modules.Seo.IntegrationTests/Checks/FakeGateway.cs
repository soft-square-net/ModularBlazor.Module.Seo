using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Checks;

/// <summary>
/// The gateway as the checks see it: Content's <c>GET /api/content/posts/{id}</c> (the whole post detail, as Content
/// writes it, for the caller <see cref="Reader"/> only), DynamicFields' fields and displays, and Storage's image
/// information. Records every request with its token and tenant.
/// </summary>
public sealed class FakeGateway : HttpMessageHandler
{
    public const string Reader = "Bearer editor";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public SourcePost Post { get; set; } = TestPosts.Good();
    public RenderCatalog Catalog { get; } = TestPosts.Catalog();
    public Dictionary<string, RenderImage> Images { get; } = TestPosts.Images();
    public HttpStatusCode? ContentAnswers { get; set; }
    public bool ContentDown { get; set; }

    /// <summary>Content's public lists (wave 9a) by path (<c>/api/content/public/lists/en</c>): the first page's JSON as Content writes it.</summary>
    public Dictionary<string, string> Lists { get; } = [];

    /// <summary>Content's post kinds with a list page, as <c>GET /api/content/public/kinds</c> writes them; null: 404.</summary>
    public string? Kinds { get; set; }

    public List<(string Method, string Path, string? Authorization, string? Tenant)> Requests { get; } = [];

    /// <summary>The bodies of the display resolve requests, as sent.</summary>
    public List<string> Resolves { get; } = [];

    /// <summary>DynamicFields' rich-result answer, as its API writes it; null: 404.</summary>
    public string? RichResultAnswer { get; set; }

    /// <summary>The bodies sent to the rich-result route.</summary>
    public List<string> RichResultRequests { get; } = [];

    /// <summary>DynamicFields' head values resolved with the kind's defaults, as its API writes them; null: 404.</summary>
    public string? SeoDefaultsAnswer { get; set; }

    /// <summary>The bodies sent to the seo-defaults route.</summary>
    public List<string> SeoDefaultsRequests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.PathAndQuery;
        var authorization = request.Headers.TryGetValues("Authorization", out var a) ? a.Single() : null;
        Requests.Add((request.Method.Method, path, authorization, request.Headers.TryGetValues(TenancyNames.Header, out var t) ? t.Single() : null));

        if (path == "/api/content/public/kinds")
            return Kinds is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Kinds, System.Text.Encoding.UTF8, "application/json") };

        if (path.StartsWith("/api/content/posts/", StringComparison.Ordinal))
        {
            if (ContentDown) throw new HttpRequestException("Content is down");
            if (ContentAnswers is { } status) return new HttpResponseMessage(status);
            return authorization == Reader && path == $"/api/content/posts/{Post.Id}"
                ? Json(PostDetail(Post))
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
        if (path.StartsWith("/api/dynamicfields/fields/", StringComparison.Ordinal))
        {
            var parts = path.Split('/'); // /api/dynamicfields/fields/{key}/versions/{n}
            var field = Catalog.Field(Uri.UnescapeDataString(parts[4]), int.Parse(parts[6]));
            return field is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : Json(new { field, versions = new[] { 1 } }, RenderJson.Options);
        }
        if (path == "/api/dynamicfields/content/rich-result")
        {
            RichResultRequests.Add(await request.Content!.ReadAsStringAsync(ct));
            return RichResultAnswer is { } answer
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound); // a DynamicFields without the route
        }
        if (path == "/api/dynamicfields/content/seo-defaults")
        {
            SeoDefaultsRequests.Add(await request.Content!.ReadAsStringAsync(ct));
            return SeoDefaultsAnswer is { } answer
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound); // a DynamicFields without the route
        }
        if (path == "/api/dynamicfields/displays/resolve")
        {
            var sent = await request.Content!.ReadAsStringAsync(ct);
            Resolves.Add(sent);
            using var body = JsonDocument.Parse(sent);
            var answers = body.RootElement.GetProperty("items").EnumerateArray().Select(i => new DisplayResolution(
                i.GetProperty("field").GetString()!, i.GetProperty("version").GetInt32(),
                i.TryGetProperty("display", out var d) ? d.GetString() : null, true, [])).ToList();
            return Json(answers, RenderJson.Options);
        }
        if (path.StartsWith("/api/content/public/lists/", StringComparison.Ordinal))
        {
            if (ContentDown) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            var list = Uri.UnescapeDataString(request.RequestUri.AbsolutePath);
            return Lists.TryGetValue(list, out var json) && request.RequestUri.Query.Contains("page=1&", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") }
                : Lists.ContainsKey(list)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"language":"en","page":2,"pageSize":100,"total":0,"items":[]}""", System.Text.Encoding.UTF8, "application/json") }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
        if (path.StartsWith("/api/storage/items/", StringComparison.Ordinal))
        {
            var id = Uri.UnescapeDataString(path.Split('/')[4]);
            return Images.TryGetValue(id, out var image)
                ? Json(new { fileId = id, image.Width, image.Height, image.Version, image.Slug, image.Formats, image.Path, image.Crops })
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    /// <summary>A post as Content's <c>PostDetail</c> serializes it: everything the checks read, and the rest they ignore.</summary>
    public static object PostDetail(SourcePost post) => new
    {
        id = post.Id,
        postKind = post.PostKind,
        pressId = "press-1",
        categoryId = "cat-1",
        title = "Cairo opens metro Line 4",
        body = post.Body ?? "",
        ownerId = "u-1",
        state = "Draft",
        version = post.Version,
        createdAt = DateTimeOffset.UnixEpoch,
        history = Array.Empty<object>(),
        publicId = "abc",
        permalink = "/api/content/public/abc",
        schemaId = post.Document.SchemaId,
        schemaVersion = post.Document.SchemaVersion,
        document = new
        {
            schemaId = post.Document.SchemaId,
            schemaVersion = post.Document.SchemaVersion,
            content = post.Document.Content,
            style = new { },
            children = (post.Document.Children ?? []).Select(Node)
        },
        translations = (post.Translations ?? []).Select(t => new
        {
            language = t.Language,
            nodes = t.Nodes!.ToDictionary(n => n.Key, n => n.Value.ToDictionary(v => v.Key, v => new { value = v.Value.Value, sourceHash = "h" })),
            updatedAt = DateTimeOffset.UnixEpoch,
            updatedBy = "u-2"
        }),
        contents = Array.Empty<object>(),
        slugs = post.Slugs,
        language = post.Language,
        actions = new { publish = true, publishOverride = false }
    };

    private static object Node(SourceNode n) => new
    {
        nodeId = n.NodeId, postKind = "post.news", schemaId = n.SchemaId, schemaVersion = n.SchemaVersion, content = n.Content,
        style = new { }, children = (n.Children ?? []).Select(Node)
    };

    private static HttpResponseMessage Json(object value, JsonSerializerOptions? options = null) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(value, options: options ?? Web) };

    /// <summary>The gateway client a check makes, for a request with <paramref name="authorization"/> and tenant <paramref name="tenant"/>.</summary>
    public SeoGateway Gateway(string? authorization = Reader, string tenant = "acme")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("api.example.com");
        context.Request.Headers[TenancyNames.Header] = tenant;
        if (authorization is not null) context.Request.Headers.Authorization = authorization;
        var tenants = Substitute.For<ITenantContext>();
        tenants.TenantId.Returns(tenant);
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(this, disposeHandler: false));
        return new SeoGateway(clients, new HttpContextAccessor { HttpContext = context }, tenants,
            Options.Create(new SeoOptions { ApiBaseUrl = "http://gateway:5080" }));
    }
}
