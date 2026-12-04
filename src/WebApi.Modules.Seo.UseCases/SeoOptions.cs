namespace soft.square.net.WebApi.Modules.Seo.UseCases;

/// <summary>Module settings (section <c>Seo</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class SeoOptions
{
    /// <summary>The largest page a list (the policy's history) returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>
    /// The gateway's internal address, where the checks call Content (<c>{ApiBaseUrl}/api/content/posts/{id}</c>),
    /// DynamicFields (fields and displays) and Storage (image sizes), with the caller's token and tenant.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "http://localhost:5080";

    /// <summary>
    /// How long a check's answer is kept for the same post version, language and policy version, in minutes (0: never
    /// kept). The SEO panel and the publish step then don't render the same version twice. Default 5.
    /// </summary>
    public int CheckCacheMinutes { get; set; } = 5;

    /// <summary>
    /// How long the tenant's concepts are kept for the keyword suggestions' text match and the "a strong match left out"
    /// rule, in minutes (Keywords is read page by page). Default 10.
    /// </summary>
    public int ConceptDirectoryMinutes { get; set; } = 10;

    /// <summary>The most concepts of a tenant the text match reads (Keywords' pages of 100). Default 2000.</summary>
    public int MaxSuggestionConcepts { get; set; } = 2000;

    /// <summary>The most manual redirects a tenant may have (Site keeps them all in memory). Default 20000.</summary>
    public int MaxRedirects { get; set; } = 20_000;
}
