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
[assembly: MenuLink("site", "Site and crawlers", "seo/site", Parent = "seo", Icon = "globe", Order = 30,
    Permissions = new[] { "seo.policy" })]
[assembly: MenuLink("search-engines", "Search engines", "seo/search-engines", Parent = "seo", Icon = "send", Order = 50,
    Permissions = new[] { "seo.notify" })]
[assembly: MenuLink("redirects", "Redirects", "seo/redirects", Parent = "seo", Icon = "external-link", Order = 40,
    Permissions = new[] { "seo.policy" })]

// The SEO panel, for hosts that do not reference this module (docs/panel.md): a pane of the ContentDesigner studio for the
// open post, and a panel beside Content's post page. Any signed-in member may see it; Content decides who may save the
// post's values, and the checks read the post as the caller.
// The studio's Designer dock (beside the canvas, Properties and Toolbox) knows it by the local id "seo".
[assembly: DockPanel("seo", "SEO", typeof(soft.square.net.Module.Seo.Panel.SeoPostPanel), ForStudio = "contentdesigner.designer",
    ForContext = new[] { "content.post" }, Area = "right", Icon = "search-check", Order = 20)]
[assembly: ContextPanel("post-panel", "SEO", typeof(soft.square.net.Module.Seo.Panel.SeoPostPanel),
    ForRoutes = new[] { "contents/posts/*" }, Icon = "search-check", Order = 40)]
