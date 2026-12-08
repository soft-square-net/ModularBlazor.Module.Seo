using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Checks;

/// <summary><c>POST /api/seo/check</c> and the publish check, end to end: the gateway faked, everything else real.</summary>
public sealed class CheckEndpointTests : IAsyncLifetime
{
    private CheckHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _host = await CheckHost.StartAsync();

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static PolicyDocument Policy(string rule, SeoLevel level)
    {
        var starter = StarterPolicy.Create();
        return starter with { Rules = [.. starter.Rules.Select(r => r.Rule == rule ? r with { Level = level } : r)] };
    }

    private async Task<HttpResponseMessage> CheckAsync(object body, string? authorization = FakeGateway.Reader) =>
        await _host.Client(authorization).PostAsJsonAsync("/api/seo/check", body, Ct);

    [Fact]
    public async Task A_good_post_passes_with_the_stored_policy_version()
    {
        await _host.StoreAsync(StarterPolicy.Create());

        var response = await CheckAsync(new { postId = "42" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = json.RootElement;
        root.GetProperty("policyVersion").GetInt32().ShouldBe(1);
        root.GetProperty("passed").GetBoolean().ShouldBeTrue();
        root.GetProperty("post").GetProperty("id").GetString().ShouldBe("42");
        root.GetProperty("post").GetProperty("version").GetInt32().ShouldBe(3);
        root.GetProperty("post").GetProperty("culture").GetString().ShouldBe("en");
        root.GetProperty("post").GetProperty("kind").GetString().ShouldBe("post.news");
        root.GetProperty("findings").EnumerateArray().Where(f => f.GetProperty("level").GetString() == "blocks").ShouldBeEmpty();
        root.TryGetProperty("notChecked", out _).ShouldBeTrue();
        root.TryGetProperty("checkedAt", out _).ShouldBeTrue();
        // Content was asked as the caller, with their tenant.
        _host.Gateway.Requests.ShouldContain(("GET", "/api/content/posts/42", FakeGateway.Reader, "acme"));
    }

    [Fact]
    public async Task A_post_kind_with_a_reference_value_is_checked()
    {
        // DynamicFields answers the kind with a Reference value (research #18): the catalog must still read, or the
        // check answers 503 and publishing stops for every post of the kind.
        var news = _host.Gateway.Catalog.Field("post.news", 1).ShouldNotBeNull();
        _host.Gateway.Catalog.Add(news with
        {
            Properties = [.. news.Properties, new DynamicFields.Rendering.Model.RenderProperty("related", "Related", DynamicFields.Rendering.Model.PropertyKind.Reference)
                { Reference = new DynamicFields.Rendering.Model.RenderReference(["post.news"], "Citation") }]
        });
        await _host.StoreAsync(StarterPolicy.Create());

        var response = await CheckAsync(new { postId = "42" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("passed").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task The_rich_result_rule_reads_what_DynamicFields_says_is_missing()
    {
        await _host.StoreAsync(StarterPolicy.Create());
        _host.Gateway.RichResultAnswer = """
            { "requirement": { "schemaType": "Recipe", "feature": "Recipe", "required": ["name","image"], "recommended": [], "source": null },
              "missing": [ { "property": "image", "required": true, "valueKey": "image", "valueLabel": "Main image" } ], "complete": false }
            """;

        using var json = JsonDocument.Parse(await (await CheckAsync(new { postId = "42" })).Content.ReadAsStringAsync(Ct));

        var finding = json.RootElement.GetProperty("findings").EnumerateArray()
            .Single(f => f.GetProperty("rule").GetString() == "rich-result-complete");
        finding.GetProperty("message").GetString()!.ShouldContain("Recipe");
        json.RootElement.GetProperty("passed").GetBoolean().ShouldBeTrue();
        using var sent = JsonDocument.Parse(_host.Gateway.RichResultRequests.ShouldHaveSingleItem());
        var root = sent.RootElement.GetProperty("root");
        root.GetProperty("field").GetString().ShouldBe("post.news");
        root.GetProperty("fieldVersion").GetInt32().ShouldBe(1);
        root.GetProperty("content").ValueKind.ShouldBe(JsonValueKind.Object);
        root.GetProperty("style").ValueKind.ShouldBe(JsonValueKind.Object);
        root.GetProperty("children").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_post_without_a_description_is_checked_with_its_kinds_default()
    {
        await _host.StoreAsync(StarterPolicy.Create());
        _host.Gateway.Post = TestPosts.Post(TestPosts.GoodValues().With(("description", null)), TestPosts.GoodBody());
        // As DynamicFields' POST /content/seo-defaults writes it (W9 P2).
        _host.Gateway.SeoDefaultsAnswer = """
            { "title": { "value": "Cairo opens metro Line 4", "source": "Fallback", "property": "headline", "template": null },
              "description": { "value": "Line 4 links Giza to New Cairo and will carry a million riders a day, the transport minister said on Sunday.",
                               "source": "Default", "property": "description", "template": "{summary}" },
              "shareTitle": { "value": "Cairo opens metro Line 4", "source": "Fallback", "property": "headline", "template": null },
              "shareDescription": { "value": "Line 4 links Giza to New Cairo and will carry a million riders a day, the transport minister said on Sunday.",
                                    "source": "Fallback", "property": "description", "template": null },
              "image": { "value": "img-lead", "source": "Fallback", "property": "image", "template": null },
              "unknownTokens": [] }
            """;

        using var json = JsonDocument.Parse(await (await CheckAsync(new { postId = "42" })).Content.ReadAsStringAsync(Ct));

        json.RootElement.GetProperty("findings").EnumerateArray().Select(f => f.GetProperty("rule").GetString())
            .ShouldNotContain("description-required");
        using var sent = JsonDocument.Parse(_host.Gateway.SeoDefaultsRequests.ShouldHaveSingleItem());
        sent.RootElement.GetProperty("culture").GetString().ShouldBe("en");
        sent.RootElement.GetProperty("root").GetProperty("field").GetString().ShouldBe("post.news");

        // A DynamicFields without the route: the post's own values, as before, and a note.
        _host.Gateway.SeoDefaultsAnswer = null;
        _host.Gateway.Post = _host.Gateway.Post with { Version = 4 };
        using var without = JsonDocument.Parse(await (await CheckAsync(new { postId = "42" })).Content.ReadAsStringAsync(Ct));
        without.RootElement.GetProperty("findings").EnumerateArray().Select(f => f.GetProperty("rule").GetString())
            .ShouldContain("description-required");
    }

    [Fact]
    public async Task Without_the_rich_result_route_the_rule_is_not_checked()
    {
        await _host.StoreAsync(StarterPolicy.Create());

        using var json = JsonDocument.Parse(await (await CheckAsync(new { postId = "42" })).Content.ReadAsStringAsync(Ct));

        json.RootElement.GetProperty("notChecked").EnumerateArray().Select(r => r.GetString()).ShouldContain("rich-result-complete");
    }

    [Fact]
    public async Task The_studio_asks_for_the_display_drafts()
    {
        await _host.StoreAsync(StarterPolicy.Create());

        var response = await _host.Client(FakeGateway.Reader).PostAsJsonAsync("/api/seo/check?displays=draft", new { postId = "42" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("displays").GetString().ShouldBe("draft");
        json.RootElement.GetProperty("keywordLinks").GetArrayLength().ShouldBe(0);
        _host.Gateway.Resolves.ShouldNotBeEmpty();
        _host.Gateway.Resolves.ShouldAllBe(b => b.Contains("\"draft\":true"));

        var refused = await CheckAsync(new { postId = "42", displays = "everything" });
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_finding_says_what_where_and_how_much()
    {
        await _host.StoreAsync(Policy("lead-image-alt", SeoLevel.Blocks));
        _host.Gateway.Post = TestPosts.Post(TestPosts.GoodValues().With(("imageAlt", null)), TestPosts.GoodBody());

        var response = await CheckAsync(new { postId = "42", version = 3, culture = "en" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("passed").GetBoolean().ShouldBeFalse();
        var finding = json.RootElement.GetProperty("findings").EnumerateArray().First();
        finding.GetProperty("rule").GetString().ShouldBe("lead-image-alt");
        finding.GetProperty("level").GetString().ShouldBe("blocks");
        finding.GetProperty("message").GetString().ShouldNotBeNullOrEmpty();
        finding.GetProperty("fix").GetString().ShouldNotBeNullOrEmpty();
        finding.GetProperty("where").GetProperty("property").GetString().ShouldBe("imageAlt");
        finding.GetProperty("where").GetProperty("culture").GetString().ShouldBe("en");
    }

    [Fact]
    public async Task A_post_the_caller_may_not_read_is_not_found()
    {
        _host.Gateway.Post = TestPosts.Good() with { Id = 43 };

        (await CheckAsync(new { postId = "42" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_language_the_post_is_not_in_is_a_bad_request()
    {
        (await CheckAsync(new { postId = "42", culture = "fr" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_bad_culture_is_a_bad_request_and_asks_Content_nothing()
    {
        (await CheckAsync(new { postId = "42", culture = "en/../x" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        _host.Gateway.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Content_down_is_service_unavailable()
    {
        _host.Gateway.ContentDown = true;

        (await CheckAsync(new { postId = "42" })).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Signed_out_is_unauthorized()
    {
        (await CheckAsync(new { postId = "42" }, authorization: null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- The publish check (IPublishCheck), as Content's publish step asks it ----

    [Fact]
    public async Task A_rule_the_stored_policy_sets_to_blocks_stops_publishing()
    {
        await _host.StoreAsync(Policy("lead-image-alt", SeoLevel.Blocks));
        _host.Gateway.Post = TestPosts.Post(TestPosts.GoodValues().With(("imageAlt", null)), TestPosts.GoodBody());

        var response = await _host.Client().PostAsJsonAsync("/publish", new PublishCheckRequest("42", 3, ["en"]), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = (await response.Content.ReadFromJsonAsync<PublishCheckResult[]>(Ct)).ShouldHaveSingleItem();
        result.Passed.ShouldBeFalse();
        var block = result.Findings.Single(f => f.Level == PublishCheckLevel.Blocks);
        block.Rule.ShouldBe("lead-image-alt");
        block.Where.ShouldBe(new PublishFindingWhere(null, "imageAlt", "en"));
    }

    [Fact]
    public async Task The_same_rule_at_warning_lets_the_post_publish()
    {
        await _host.StoreAsync(Policy("lead-image-alt", SeoLevel.Warning));
        _host.Gateway.Post = TestPosts.Post(TestPosts.GoodValues().With(("imageAlt", null)), TestPosts.GoodBody());

        var response = await _host.Client().PostAsJsonAsync("/publish", new PublishCheckRequest("42", 3, ["en"]), Ct);

        var result = (await response.Content.ReadFromJsonAsync<PublishCheckResult[]>(Ct)).ShouldHaveSingleItem();
        result.Passed.ShouldBeTrue();
        result.Findings.ShouldContain(f => f.Rule == "lead-image-alt" && f.Level == PublishCheckLevel.Warning);
    }
}
