using System.Security.Claims;
using System.Text.Encodings.Web;
using Ardalis.Specification.EntityFrameworkCore;
using NSubstitute;
using soft.square.net.WebApi.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;
using soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.Web.Configurations;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Checks;

/// <summary>
/// A test server with the module's check: <c>POST /api/seo/check</c> through the module's own mediator, the checker,
/// the real gateway clients (over <see cref="FakeGateway"/>), DynamicFields' renderer and the policy stored in SQLite
/// (<see cref="SeoDatabase"/>). <c>POST /publish</c> stands in for Content's publish step: it asks every
/// <see cref="IPublishCheck"/> of the module's services, in the request's scope, as the publisher.
/// </summary>
public sealed class CheckHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    public FakeGateway Gateway { get; } = new();
    public SeoDatabase Database { get; } = new();
    public string Tenant { get; }

    private CheckHost(string tenant)
    {
        Tenant = tenant;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        var s = builder.Services;
        s.AddRouting();
        s.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, BearerIsEnough>("Test", _ => { });
        s.AddAuthorization();
        // As the platform sets it (PlatformLocalization): the culture from ?culture= or Accept-Language, ar and en.
        s.AddRequestLocalization(o =>
        {
            o.SetDefaultCulture("en").AddSupportedCultures("en", "ar").AddSupportedUICultures("en", "ar");
            o.RequestCultureProviders = [new QueryStringRequestCultureProvider(), new AcceptLanguageHeaderRequestCultureProvider()];
        });

        // What the platform gives the module, and the module's data, on the test database.
        var tenants = Substitute.For<ITenantContext>();
        tenants.TenantId.Returns(tenant);
        tenants.Tenant.Returns(new TenantInfo(tenant, tenant, TenantStatus.Active, [], "", ""));
        s.AddSingleton(tenants);
        s.AddScoped(_ => Database.For(tenants));
        s.AddScoped<IReadRepository<SeoPolicy>>(sp => new EfRepository<SeoPolicy>(sp.GetRequiredService<SeoDbContext>()));
        s.AddSingleton<IOptions<SeoOptions>>(Options.Create(new SeoOptions { ApiBaseUrl = "http://gateway:5080" }));

        // The module's registrations for the checks (ServiceConfigs and InfrastructureServiceExtensions), the gateway faked.
        s.AddSingleton<IRuleCatalog, BuiltInRuleCatalog>();
        s.AddScoped<PolicyReader>();
        foreach (var rule in BuiltInPageRules.All) s.AddSingleton(rule);
        s.AddDynamicFieldsRendering();
        s.AddSeoRendering();
        s.AddScoped<ILinkGraphStore>(sp => new LinkGraphStore(sp.GetRequiredService<SeoDbContext>()));
        s.AddScoped<IndexedRelatedPosts>();
        s.AddScoped<IRelatedPostSource>(sp => sp.GetRequiredService<IndexedRelatedPosts>());
        s.AddMemoryCache();
        s.TryAddSingleton(TimeProvider.System);
        s.AddScoped<PostChecker>();
        s.AddScoped<IPublishCheck, SeoPublishCheck>();
        s.AddHttpContextAccessor();
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Gateway, disposeHandler: false));
        s.AddSingleton(clients);
        s.AddScoped<SeoGateway>();
        s.AddScoped<IPostSource, ContentPostSource>();
        s.AddScoped<IRenderCatalogSource, GatewayRenderCatalogSource>();
        s.AddScoped<IImageSource, StorageImageSource>();
        s.AddScoped<IRichResultSource, GatewayRichResultSource>();
        s.AddScoped<ISeoDefaultsSource, GatewaySeoDefaultsSource>();
        s.AddScoped<IConceptSource, KeywordsConceptSource>();
        // Phase 3: the site's public answers (the indexable flag on, as in production).
        var indexing = Substitute.For<soft.square.net.WebApi.Contracts.Indexing.IEnvironmentIndexing>();
        indexing.Indexable.Returns(true);
        s.AddSingleton(indexing);
        s.AddSingleton<soft.square.net.WebApi.Modules.Seo.UseCases.Site.SiteIndexing>();
        s.AddScoped<IReadRepository<soft.square.net.WebApi.Modules.Seo.Core.Site.Redirect>>(sp =>
            new EfRepository<soft.square.net.WebApi.Modules.Seo.Core.Site.Redirect>(sp.GetRequiredService<SeoDbContext>()));
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteFile, soft.square.net.WebApi.Modules.Seo.UseCases.Site.RobotsFile>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteFile, soft.square.net.WebApi.Modules.Seo.UseCases.Site.TdmRepFile>();
        // Wave 10b: the sitemaps, feeds and llms.txt over Content's public lists (the gateway faked).
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteLists, ContentSiteLists>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.SiteCatalog>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.SitemapPlan>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteFile, soft.square.net.WebApi.Modules.Seo.UseCases.Site.SitemapIndexFile>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteFile, soft.square.net.WebApi.Modules.Seo.UseCases.Site.NewsSitemapFile>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteFile, soft.square.net.WebApi.Modules.Seo.UseCases.Site.SitemapPartFile>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteFile, soft.square.net.WebApi.Modules.Seo.UseCases.Site.FeedFile>();
        s.AddScoped<soft.square.net.WebApi.Modules.Seo.UseCases.Site.ISiteFile, soft.square.net.WebApi.Modules.Seo.UseCases.Site.LlmsTxtFile>();
        s.AddMediatorSourceGen();

        _app = builder.Build();
        _app.UseRequestLocalization();
        _app.UseAuthentication();
        _app.UseAuthorization();
        Web.Checks.Check.Map(_app.MapGroup("/api/seo/check"));
        var site = _app.MapGroup("/api/seo/site");
        Web.Site.GetSiteSettings.Map(site);
        Web.Site.GetSiteRedirects.Map(site);
        Web.Site.GetSiteHead.Map(site);
        Web.Site.GetSiteProfile.Map(site);
        Web.Site.GetSiteFile.Map(site);
        _app.MapPost("/publish", async (PublishCheckRequest request, IEnumerable<IPublishCheck> checks, CancellationToken ct) =>
            Results.Ok(await Task.WhenAll(checks.Select(c => c.CheckAsync(request, ct)))));
    }

    public static async Task<CheckHost> StartAsync(string tenant = "acme")
    {
        var host = new CheckHost(tenant);
        await host._app.StartAsync();
        return host;
    }

    /// <summary>Stores a policy as the tenant's next version.</summary>
    public async Task StoreAsync(PolicyDocument policy)
    {
        await using var context = Database.For(Tenant);
        context.Add(SeoPolicy.Create(policy, RuleCatalog.Find, "editor", DateTimeOffset.UtcNow, "test"));
        await context.SaveChangesAsync();
    }

    public HttpClient Client(string? authorization = FakeGateway.Reader)
    {
        var http = _app.GetTestClient();
        if (authorization is not null) http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", authorization);
        http.DefaultRequestHeaders.TryAddWithoutValidation(TenancyNames.Header, Tenant);
        return http;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        Database.Dispose();
    }

    /// <summary>Signed in when the request carries a bearer token (who it is matters to Content, not here).</summary>
    private sealed class BearerIsEnough(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.Ordinal)
                ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "u-1")], "Test")), "Test"))
                : AuthenticateResult.NoResult());
    }
}
