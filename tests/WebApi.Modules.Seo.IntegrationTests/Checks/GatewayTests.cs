using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Checks;

/// <summary>The checks' clients for Content, DynamicFields and Storage, over HTTP through the gateway, as the caller.</summary>
public sealed class GatewayTests
{
    private readonly FakeGateway _gateway = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ContentPostSource Posts(string? authorization = FakeGateway.Reader) =>
        new(_gateway.Gateway(authorization), NullLogger<ContentPostSource>.Instance);

    [Fact]
    public async Task The_post_is_read_from_Content_as_the_caller_with_their_tenant()
    {
        _gateway.Post = TestPosts.Post(TestPosts.GoodValues(), TestPosts.GoodBody(),
            translations: [TestPosts.Translation("ar", new() { ["headline"] = "عنوان" }, new() { ["p1"] = new() { ["text"] = "<p>نص</p>" } })],
            slugs: new Dictionary<string, string> { ["en"] = "cairo-metro", ["ar"] = "مترو" }) with { Language = "en" };

        var (status, post) = await Posts().GetAsync("42", Ct);

        status.ShouldBe(PostReadStatus.Found);
        _gateway.Requests.ShouldHaveSingleItem().ShouldBe(("GET", "/api/content/posts/42", FakeGateway.Reader, "acme"));
        post!.PostKind.ShouldBe("post.news");
        post.Version.ShouldBe(3);
        post.Language.ShouldBe("en");
        post.Document.Children!.Select(c => c.NodeId).ShouldBe(["p1", "h1", "p2", "i1"]);
        post.Translations!.ShouldHaveSingleItem().Nodes!["$root"]["headline"].Value.GetString().ShouldBe("عنوان");
        post.Slugs!["ar"].ShouldBe("مترو");

        // Read through the overlay: the Arabic page has the Arabic headline and paragraph.
        var arabic = PostLanguage.Of(post, "ar")!;
        CheckContextText(arabic.Tree.Content, "headline").ShouldBe("عنوان");
        arabic.Tree.Children![0].Content.GetProperty("text").GetString().ShouldBe("<p>نص</p>");
    }

    private static string? CheckContextText(System.Text.Json.JsonElement content, string key) => CheckContext.TextOf(content, key);

    [Theory]
    [InlineData(HttpStatusCode.NotFound, PostReadStatus.NotFound)]
    [InlineData(HttpStatusCode.Forbidden, PostReadStatus.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError, PostReadStatus.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, PostReadStatus.Unavailable)]
    public async Task What_Content_answers_is_what_the_check_says(HttpStatusCode answer, PostReadStatus expected)
    {
        _gateway.ContentAnswers = answer;

        (await Posts().GetAsync("42", Ct)).Status.ShouldBe(expected);
    }

    [Fact]
    public async Task The_post_kinds_with_a_list_page_are_read_from_Content()
    {
        var lists = new ContentSiteLists(_gateway.Gateway(null), NullLogger<ContentSiteLists>.Instance);

        (await lists.KindsAsync(Ct)).ShouldBeEmpty(); // an older Content without the route

        _gateway.Kinds = """[{ "key": "post.recipe", "urlPrefix": "recipes", "names": { "en": "Recipes" } }]""";

        (await lists.KindsAsync(Ct)).ShouldHaveSingleItem().ShouldBe(new("post.recipe", "recipes"));
    }

    [Fact]
    public async Task A_caller_who_may_not_read_the_post_gets_not_found()
    {
        (await Posts("Bearer someone-else").GetAsync("42", Ct)).Status.ShouldBe(PostReadStatus.NotFound);
    }

    [Fact]
    public async Task Content_down_is_unavailable()
    {
        _gateway.ContentDown = true;

        (await Posts().GetAsync("42", Ct)).Status.ShouldBe(PostReadStatus.Unavailable);
    }

    [Fact]
    public async Task Fields_and_displays_come_from_DynamicFields_through_the_library()
    {
        var catalog = new GatewayRenderCatalogSource(_gateway.Gateway(tenant: "gateway-tests"));

        var field = await catalog.FieldAsync("post.news", 1, Ct);
        var displays = await catalog.ResolveAsync([new DisplayRequest("post.news", 1, "full")], Ct);

        field.ShouldNotBeNull().SchemaType.ShouldBe("NewsArticle");
        displays.ShouldHaveSingleItem().FieldFound.ShouldBeTrue();
        _gateway.Requests.ShouldContain(r => r.Path == "/api/dynamicfields/fields/post.news/versions/1" && r.Authorization == FakeGateway.Reader);
        _gateway.Requests.ShouldContain(r => r.Path == "/api/dynamicfields/displays/resolve" && r.Tenant == "gateway-tests");
    }

    [Fact]
    public async Task Image_sizes_come_from_Storage_and_other_files_are_left_out()
    {
        var images = new StorageImageSource(_gateway.Gateway(), NullLogger<StorageImageSource>.Instance);

        var found = await images.ImagesAsync(["img-lead", "doc-1"], Ct);

        found.Keys.ShouldBe(["img-lead"]);
        found["img-lead"].Width.ShouldBe(1600);
        found["img-lead"].FileId.ShouldBe("img-lead");
        images.AssetOrigin.ShouldBe("https://api.example.com");
        _gateway.Requests.ShouldContain(r => r.Path == "/api/storage/items/img-lead/image");
    }

    [Fact]
    public async Task No_files_asks_Storage_nothing()
    {
        await new StorageImageSource(_gateway.Gateway(), NullLogger<StorageImageSource>.Instance).ImagesAsync([], Ct);

        _gateway.Requests.ShouldBeEmpty();
    }
}
