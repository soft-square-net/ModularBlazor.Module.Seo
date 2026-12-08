using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;
using soft.square.net.WebApi.Modules.Seo.Tests.Checks;
using soft.square.net.WebApi.Modules.Seo.Web.Extensions;
using ProblemTitles = soft.square.net.WebApi.Modules.Seo.Web.Extensions.ResultExtensions;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Checks;

/// <summary>
/// Seo's own error answers are problem details in the caller's language (Accept-Language, as the platform reads it):
/// the title and the detail; the status code stays the machine-readable part.
/// </summary>
public sealed class LocalizedProblemTests : IAsyncLifetime
{
    private CheckHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _host = await CheckHost.StartAsync();

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private async Task<(HttpStatusCode Status, string? Title, string? Detail)> ProblemAsync(HttpRequestMessage request, string language)
    {
        request.Headers.AcceptLanguage.ParseAdd(language);
        var response = await _host.Client(request.RequestUri!.OriginalString.StartsWith("/api/seo/site", StringComparison.Ordinal) ? null : FakeGateway.Reader)
            .SendAsync(request, Ct);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (response.StatusCode, body.GetProperty("title").GetString(), body.TryGetProperty("detail", out var d) ? d.GetString() : null);
    }

    private static HttpRequestMessage Check(object body) => new(HttpMethod.Post, "/api/seo/check") { Content = JsonContent.Create(body) };

    [Fact]
    public async Task Content_down_is_503_in_English()
    {
        _host.Gateway.ContentDown = true;

        var (status, title, detail) = await ProblemAsync(Check(new { postId = "42" }), "en");

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        title.ShouldBe("A service it needs is not available.");
        detail.ShouldBe(SeoCheckProblems.ContentDown);
    }

    [Fact]
    public async Task Content_down_is_503_in_Arabic()
    {
        _host.Gateway.ContentDown = true;

        var (status, title, detail) = await ProblemAsync(Check(new { postId = "42" }), "ar");

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        title.ShouldBe("خدمة يحتاجها غير متاحة.");
        detail.ShouldBe(Texts.Arabic[SeoCheckProblems.ContentDown]);
    }

    [Fact]
    public async Task A_bad_request_is_in_the_callers_language()
    {
        var en = await ProblemAsync(Check(new { postId = "42", culture = "en/../x" }), "en");
        en.Status.ShouldBe(HttpStatusCode.BadRequest);
        en.Title.ShouldBe("The request is not valid.");
        en.Detail.ShouldBe("The culture is a language tag such as ar, en or en-GB.");

        var ar = await ProblemAsync(Check(new { postId = "42", culture = "en/../x" }), "ar-EG");
        ar.Status.ShouldBe(HttpStatusCode.BadRequest);
        ar.Title.ShouldBe("الطلب غير صالح.");
        ar.Detail.ShouldBe("اللغة وسم لغة مثل ar أو en أو en-GB.");
    }

    [Fact]
    public async Task A_post_the_caller_may_not_read_is_not_found_in_Arabic_with_its_id()
    {
        _host.Gateway.Post = TestPosts.Good() with { Id = 43 };

        var (status, title, detail) = await ProblemAsync(Check(new { postId = "42" }), "ar");

        status.ShouldBe(HttpStatusCode.NotFound);
        title.ShouldBe("لم يُعثر عليه.");
        detail.ShouldBe("لم يُعثر على المنشور 42.");
    }

    [Fact]
    public async Task A_site_file_Content_cannot_list_is_503_in_both_languages()
    {
        // The sitemaps need a site: a profile per language and the primary host (as SiteEndpointTests' site).
        await _host.StoreAsync(StarterPolicy.Create() with
        {
            Profiles = new Dictionary<string, PublicationProfile> { ["en"] = new(Name: "Daily"), ["ar"] = new(Name: "اليومية") },
            Publication = new PublicationSettings(false, "www.daily.com")
        });
        _host.Gateway.ContentDown = true;

        var en = await ProblemAsync(new HttpRequestMessage(HttpMethod.Get, "/api/seo/site/sitemap.xml"), "en");
        en.Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        en.Detail.ShouldBe(GetSiteFileHandler.SiteListsDown);

        var ar = await ProblemAsync(new HttpRequestMessage(HttpMethod.Get, "/api/seo/site/sitemap.xml"), "ar");
        ar.Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        ar.Title.ShouldBe("خدمة يحتاجها غير متاحة.");
        ar.Detail.ShouldBe("تعذّرت قراءة قوائم وحدة المحتوى؛ حاول مرة أخرى لاحقًا.");
    }

    [Theory]
    [InlineData(StatusCodes.Status400BadRequest, "The request is not valid.", "الطلب غير صالح.")]
    [InlineData(StatusCodes.Status401Unauthorized, "Sign in first.", "سجّل الدخول أولاً.")]
    [InlineData(StatusCodes.Status403Forbidden, "You may not do this.", "لا يحق لك فعل هذا.")]
    [InlineData(StatusCodes.Status404NotFound, "It was not found.", "لم يُعثر عليه.")]
    [InlineData(StatusCodes.Status409Conflict, "It changed meanwhile.", "تغيّر في أثناء ذلك.")]
    [InlineData(StatusCodes.Status503ServiceUnavailable, "A service it needs is not available.", "خدمة يحتاجها غير متاحة.")]
    [InlineData(StatusCodes.Status500InternalServerError, "Something went wrong on the server.", "حدث خطأ في الخادم.")]
    public void Every_status_has_its_title_in_both_languages(int status, string english, string arabic)
    {
        In("en", () => ProblemTitles.Title(status)).ShouldBe(english);
        In("ar", () => ProblemTitles.Title(status)).ShouldBe(arabic);
    }

    [Fact]
    public void The_results_status_and_messages_are_kept()
    {
        var problem = In("ar", () => Result.Unavailable(SeoCheckProblems.DynamicFieldsDown).ToProblem().ProblemDetails);

        problem.Status.ShouldBe(StatusCodes.Status503ServiceUnavailable);
        problem.Title.ShouldBe("خدمة يحتاجها غير متاحة.");
        problem.Detail.ShouldBe(Texts.Arabic[SeoCheckProblems.DynamicFieldsDown]);
    }

    [Fact]
    public void A_missing_field_keeps_its_name_and_version_in_Arabic()
    {
        var error = SeoCheckProblems.NoFieldDetail("post.news", 3);

        In("en", () => SeoCheckProblems.Localize(error)).ShouldBe("DynamicFields gave no field post.news version 3 to render the post with.");
        In("ar", () => SeoCheckProblems.Localize(error)).ShouldBe("لم تُعطِ وحدة الحقول الديناميكية الحقل post.news بالإصدار 3 لعرض المنشور به.");
        In("ar", () => SeoCheckProblems.Reason([error])).ShouldBe(Texts.Arabic[SeoCheckProblems.NoField]);
    }

    private static T In<T>(string culture, Func<T> run)
    {
        var (ui, current) = (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = new CultureInfo(culture);
        try { return run(); }
        finally { (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture) = (ui, current); }
    }
}
