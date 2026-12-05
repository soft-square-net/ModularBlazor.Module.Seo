using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using System.Text.Json;
using soft.square.net.Content.Contracts;
using soft.square.net.WebApi.Contracts.Cdn;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Site;

/// <summary>MD3: what a file withdrawn from a live post does to the crawl files and to a CDN.</summary>
public sealed class WithdrawnAssetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SiteCacheEpochs _epochs = new();
    private readonly ITenantContext _tenant = Substitute.For<ITenantContext>();
    private readonly ICdnCache _cdn = Substitute.For<ICdnCache>();

    public WithdrawnAssetTests()
    {
        _tenant.TenantId.Returns("acme");
        _cdn.PurgeAsync(Arg.Any<CdnPurgeRequest>(), Arg.Any<CancellationToken>()).Returns(CdnPurgeOutcome.Purged);
    }

    private WithdrawnAssetHandler Handler(bool withCdn = true)
    {
        var services = new ServiceCollection();
        if (withCdn) services.AddSingleton(_cdn);
        return new WithdrawnAssetHandler(_epochs, _tenant, services.BuildServiceProvider(), NullLogger<WithdrawnAssetHandler>.Instance);
    }

    private static IntegrationEnvelope Updated(string change, string type = ContentEventTypes.PostUpdated) =>
        new(Guid.NewGuid(), type, "acme", "post:p1", DateTimeOffset.UnixEpoch, "test", "content",
            JsonSerializer.SerializeToElement(new { postId = 42, publicId = "p1", version = 3, change }, JsonSerializerOptions.Web), null, null);

    [Fact]
    public async Task A_withdrawal_refreshes_the_tenants_files_and_purges_the_post_hard()
    {
        await Handler().HandleAsync(Updated("asset-withdrawn"), Ct);

        _epochs.Of("acme").ShouldBe(1);
        _epochs.Of("other").ShouldBe(0);
        await _cdn.Received(1).PurgeAsync(
            Arg.Is<CdnPurgeRequest>(r => r.Hard && r.Tags.Count == 1 && r.Tags[0] == "post-42"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Other_changes_are_left_alone()
    {
        await Handler().HandleAsync(Updated("republished"), Ct);

        _epochs.Of("acme").ShouldBe(0);
        await _cdn.DidNotReceive().PurgeAsync(Arg.Any<CdnPurgeRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_purge_that_fails_is_tried_again_with_the_event()
    {
        _cdn.PurgeAsync(Arg.Any<CdnPurgeRequest>(), Arg.Any<CancellationToken>()).Returns(CdnPurgeOutcome.Failed);

        await Should.ThrowAsync<InvalidOperationException>(() => Handler().HandleAsync(Updated("asset-withdrawn"), Ct));
    }

    [Fact]
    public async Task Without_a_CDN_the_files_are_still_refreshed()
    {
        await Handler(withCdn: false).HandleAsync(Updated("asset-withdrawn"), Ct);

        _epochs.Of("acme").ShouldBe(1);
    }

    [Fact]
    public async Task After_a_withdrawal_the_lists_are_read_again()
    {
        var lists = Substitute.For<ISiteLists>();
        lists.PageAsync(Arg.Any<SiteListQuery>(), Arg.Any<CancellationToken>())
            .Returns(new SiteListPage("en", 1, 100, 0, null, null, []));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var catalog = new SiteCatalog(lists, Substitute.For<ILinkGraphStore>(), cache, _tenant, Options.Create(new SeoOptions()), _epochs);

        await catalog.PostsAsync("en", Ct);
        await catalog.PostsAsync("en", Ct);
        await lists.Received(1).PageAsync(Arg.Any<SiteListQuery>(), Arg.Any<CancellationToken>());

        await Handler().HandleAsync(Updated("asset-withdrawn"), Ct);
        await catalog.PostsAsync("en", Ct);

        await lists.Received(2).PageAsync(Arg.Any<SiteListQuery>(), Arg.Any<CancellationToken>());
    }
}
