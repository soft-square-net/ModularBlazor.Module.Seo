using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// Open to every signed-in user: any member of a tenant may read its SEO policy; changing it needs seo.policy, which the
// API checks and the pages show. The API is tenant-bound, so sign in to a tenant to use it.
[assembly: ClientModule(Name = "SEO", Layout = "default", RoutePrefixes = new[] { "seo" },
    Dependencies = new[] { "WebApi.Modules.Seo.Client" }, Styles = new[] { "seo.css" },
    NavTitle = "SEO", NavHref = "seo/policy", NavOrder = 60)]

// The menu (it replaces the NavTitle entry): one group with a link per page, for those who look after the policy.
[assembly: MenuGroup("seo", "SEO", Icon = "search", Order = 60)]
[assembly: MenuLink("policy", "SEO policy", "seo/policy", Parent = "seo", Icon = "shield-check", Order = 10,
    Permissions = new[] { "seo.policy" })]
[assembly: MenuLink("profile", "Publication profile", "seo/profile", Parent = "seo", Icon = "building-2", Order = 20,
    Permissions = new[] { "seo.policy" })]
