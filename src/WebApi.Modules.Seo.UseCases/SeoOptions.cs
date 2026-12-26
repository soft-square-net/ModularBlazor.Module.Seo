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
    /// The site's public address, e.g. <c>http://{tenant}.localhost:5280</c> (<c>{tenant}</c> is the tenant id), as
    /// <c>Site:PublicBaseUrl</c> of Module.Site. The hosts of the publication profile are names without a port: the feeds,
    /// the sitemaps, <c>llms.txt</c> and <c>robots.txt</c> take the scheme and port from here for this host. Empty (the
    /// default): <c>https</c> on its standard port.
    /// </summary>
    public string PublicBaseUrl { get; set; } = "";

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

    /// <summary>
    /// The most posts per language the sitemaps list (Content's public lists are read 100 at a time, and kept five
    /// minutes). Default 100000.
    /// </summary>
    public int SitemapMaxPosts { get; set; } = 100_000;

    /// <summary>The most sections the sitemaps and <c>llms.txt</c> look at (each is one call to Content's lists per language). Default 200.</summary>
    public int SitemapMaxSections { get; set; } = 200;

    /// <summary>The most tags (concepts posts name, the most named first) the sitemaps look at (one call to Content's lists each per language). Default 1000.</summary>
    public int SitemapMaxTags { get; set; } = 1_000;

    /// <summary>The posts of a feed (RSS and Atom), newest first. Default 30.</summary>
    public int FeedItems { get; set; } = 30;

    /// <summary>The site's languages when the publication profile names none: the sitemaps and feeds cover these. Default en, ar.</summary>
    public string[] SiteLanguages { get; set; } = ["en", "ar"];

    /// <summary>Published tournaments (Module.Tournament) in the sitemaps.</summary>
    public TournamentSitemapOptions Tournaments { get; set; } = new();

    /// <summary>Property listings (Module.RealEstate) in the sitemaps.</summary>
    public RealEstateSitemapOptions RealEstate { get; set; } = new();
}

/// <summary>Tournaments in the sitemaps (section <c>Seo:Tournaments</c>).</summary>
public sealed class TournamentSitemapOptions
{
    /// <summary>List the published tournaments of Module.Tournament (read through the gateway, anonymously) in <c>sitemap-tournaments.xml</c>. A tenant without the module has none, and no part is made.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The address of the pages: <c>/{language}/{PathPrefix}</c> (the list) and <c>/{language}/{PathPrefix}/{id}</c>, as <c>Site:Tournaments:Prefix</c> of Module.Site. Set both together.</summary>
    public string PathPrefix { get; set; } = "tournaments";

    /// <summary>The most tournaments the part lists (the list is read 100 at a time). Default 5000.</summary>
    public int MaxTournaments { get; set; } = 5_000;

    /// <summary>Also list each match's own page, <c>/{language}/{PathPrefix}/{id}/matches/{number}</c> (read from <c>GET /api/tournament/public/matches</c>; a match with two teams known and not a bye). A Tournament without that list adds none.</summary>
    public bool IncludeMatches { get; set; } = true;

    /// <summary>The most matches the part lists, over all tournaments (newest tournaments first). Default 20000.</summary>
    public int MaxMatches { get; set; } = 20_000;

    /// <summary>Also list each team's own page, <c>/{language}/{PathPrefix}/{id}/teams/{teamId}</c> (the team ids come from <c>GET /api/tournament/public/matches</c>). A Tournament that does not give team ids adds none.</summary>
    public bool IncludeTeams { get; set; } = true;

    /// <summary>The most team pages the part lists, over all tournaments (newest tournaments first). Default 20000.</summary>
    public int MaxTeams { get; set; } = 20_000;
}

/// <summary>Property listings in the sitemaps (section <c>Seo:RealEstate</c>).</summary>
public sealed class RealEstateSitemapOptions
{
    /// <summary>List the listings on the market of Module.RealEstate (read through the gateway, anonymously) in <c>sitemap-properties.xml</c>. A tenant without the module has none, and no part is made.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The address of the pages: <c>/{language}/{PathPrefix}</c> (the search) and <c>/{language}/{PathPrefix}/{id}</c>, as the <c>Prefix</c> of <c>Site:ModulePages:realestate</c> of Module.Site. Set both together.</summary>
    public string PathPrefix { get; set; } = "properties";

    /// <summary>The most listings the part lists (the feed is read 100 at a time). Default 5000.</summary>
    public int MaxListings { get; set; } = 5_000;
}
