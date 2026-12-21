namespace soft.square.net.WebApi.Modules.Seo.UseCases;

/// <summary>
/// The module's permissions, named <c>seo.&lt;action&gt;</c>. Declare every permission the module uses (the manifest
/// lists <see cref="All"/>); activation fails on an undeclared one. Admins grant them per tenant. Reading the policy
/// needs none: any signed-in member of the tenant may (editors see why a post is held). The other permissions of the
/// design (<c>seo.redirects</c>, <c>seo.review</c>, <c>seo.reports</c>, <c>seo.migration</c>) come with their phases.
/// </summary>
public static class SeoPermissions
{
    /// <summary>Change the tenant's SEO policy: the rules, their levels and limits, the publication profile.</summary>
    public const string Policy = "seo.policy";

    /// <summary>Mark and unmark cornerstone posts (the main post about its concepts; wave 6c).</summary>
    public const string Cornerstones = "seo.cornerstones";

    /// <summary>Read the SEO reports: the orphan report (wave 7b), later the dashboard, broken links, 404s, heavy pages.</summary>
    public const string Reports = "seo.reports";

    /// <summary>Read and change what the module tells search engines when a post changes (IndexNow, Google's Search Console and Indexing API), read the log and send now.</summary>
    public const string Notify = "seo.notify";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Policy, "Change the SEO policy: which rules warn or block publishing, their limits, and the publication profile."),
        new(Cornerstones, "Mark and unmark cornerstone posts: the main post about its concepts, which other posts about them should link to."),
        new(Reports, "Read the SEO reports: posts nothing links to (orphans), and later the dashboard, broken links and 404s."),
        new(Notify, "Tell search engines when a post changes: choose the engines (IndexNow, Google), keep their keys, read what was sent and send now.")
    ];
}
