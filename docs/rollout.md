# Rollout (plan)

Status: **phases 1 and 2 built and merged; phase 3 proposed**, part of the Module.Seo design ([design.md](design.md)). How
the SEO design and the displays design (DynamicFields `docs/displays.md`) get built: phases 1 to 3 in detail, the rest
as an outline to detail later.

## Contents

1. [Decisions](#decisions)
2. [How each wave runs](#how-each-wave-runs)
3. [Phase 1 in waves](#phase-1-in-waves)
4. [Done means](#done-means)
5. [Phase 2: the body, links and suggestions](#phase-2-the-body-links-and-suggestions)
6. [Phase 3: the site](#phase-3-the-site)
7. [After phase 3](#after-phase-3)

## Decisions

- **Displays come first.** Module.Seo checks read the rendered page, so the displays renderer
  (`DynamicFields.Rendering`) and the display model are built before Module.Seo's checks.
- **Checks run on save and before publishing**, plus a "Validate" button in the SEO panel. They don't re-run while
  the editor types.
- **The design PRs are merged before building starts**: Module.Seo `docs/design` (#1) and DynamicFields
  `docs/displays` (#20). Build sessions start from `main`.
- **Each phase is planned in detail when the one before it is merged.** Phases 1 to 3 are detailed here; phases 4–7
  are an outline.

## How each wave runs

- A wave is a set of sessions that can run at the same time: **one session per repo**, each in its own worktree, each
  ending in one PR. No two sessions in a wave touch the same repo.
- Nothing is merged by a session. Between waves you review and merge the wave's PRs; the next wave starts from `main`.
- Each PR carries its own tests. The golden-file and JSON-LD tests ([operations.md](operations.md)) start in wave 2
  and grow with every PR after it.
- A wave ends with the playground running the modules together, checked in the browser.

## Phase 1 in waves

Phase 1 is "the gate and the checks": a post can't be published while it breaks a rule set to *blocks*, unless
someone with `content.publish-override` publishes anyway (recorded).

### Wave 1: foundations

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 1a | DynamicFields | **The display model**: displays per field with key and title, Default and device trees, node ids, validation against the field, drafts, revisions and publishing, `dynamicfields.displays`, `POST /displays/resolve`, `dynamicfields.display-published.v1`. `block.body`, `block.section`, `schemaProperty` on child rules. The starter `seo` values (`seoTitle`, `ogTitle`, …, `canonical`, `noindex`). | — |
| 1b | Storage | **Renditions on demand**: sizes, WebP/AVIF/JPEG, the five ratio crops around a **focal point** set in the image editor, versioned `immutable` URLs, readable file names. | — |
| 1c | Platform | **Contracts**: `IPublishCheck` (with the result shape: rule, level, message, where), `IKeywordSuggester`, `ITrendSource`, `ICdnPurger`; the **indexable** flag per environment (setting only; Site uses it in phase 3). | — |

### Wave 2: the renderer, the gate, the module

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 2a | DynamicFields | **`DynamicFields.Rendering`**: node renderers for the web, device-tree fallback, SEO roles (one `<h1>`), heading levels from the outline, the page's head, JSON-LD (typed concepts, image credit and license), `srcset` from Storage renditions. **Starter displays** for today's post kinds and blocks. The Blazor `<FieldDisplay>` component. Golden-file tests start here. AMP trees: rendered only when the tenant's AMP setting is on. | 1a, 1b |
| 2b | Content | **The gate**: Content asks every `IPublishCheck` provider before publishing; blocks stop it; **`content.publish-override`** publishes anyway with a reason, recorded in the post's history. The SEO values stored on posts. | 1a, 1c |
| 2c | Module.Seo | **The module**, from ModuleTemplate: the **SEO policy** (rules and levels per post kind and language, starter policy) and the **publication profile**, their screens, API and data, `seo.policy`. | 1c |

### Wave 3: the checks and the editors

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 3a | Module.Seo | **The checks**: `POST /api/seo/check`, rendering the post itself with `DynamicFields.Rendering`, the **built-in page rules** ([page-rules.md](page-rules.md)): title and description in pixels, images, body length per kind, headings, slug, social sets, translations. Its **`IPublishCheck` provider**. Starter limits per language (Arabic headlines measured separately). | 2a, 2b, 2c |
| 3b | DynamicFields | **The field builder's Displays tab**: list, outline, property grid, device switcher, live preview, draft and publish. | 2a |
| 3c | Content | **Server render**: `GET /api/content/posts/{id}/render` (and by public id) with the library; the post page renders through displays. | 2a |

### Wave 4: the SEO panel and the whole flow

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 4a | Module.Seo | **The SEO panel**: in Content's post page and ContentDesigner's studio, the post's SEO values (title, description, the two social sets, canonical, `noindex`), the check results with "go to" links, **Validate**, a search-result and social-card preview. | 3a |
| 4b | ContentDesigner | **Hosting the panel** in the studio's dock; the studio's canvas renders blocks through their `default` display when the field has one (templates still work). | 3a, 3c |
| 4c | Samples / playground | **The whole flow**: a writer saves a post and sees warnings, a block stops publishing, an editor overrides it with a reason; golden files for the starter displays in every device and language. Fixes go back to the owning repo's PR. | 4a, 4b |

## Done means

- A post whose title is too long, has no lead image or no `<h1>` shows it in the SEO panel on save.
- A rule set to *blocks* stops publishing; `content.publish-override` publishes anyway and the history says who and
  why.
- The rendered page has one `<h1>`, ordered headings, `srcset` and sizes on images, the head tags and JSON-LD, and the
  golden files show them.
- Tenants without Module.Seo publish as before.

Phase 1 passed every point above in the whole-flow test (Samples #7), with the fixes in Platform #115 and
ContentDesigner #33.

## Phase 2: the body, links and suggestions

Phase 2 builds **Displays D2** (the body tree, displays in place of block templates) and **SEO phase 2** (keyword
links, the link graph, related posts, keyword suggestions) together, because the SEO rules need the body to be part of
the post's document.

### Decisions for phase 2

From the whole-flow test (Samples #7):

- **The body moves into the document.** Content's legacy `body` text isn't part of the DynamicFields document, so it
  is never rendered and `body-min-words` counts 0. D2's one-time migration wraps each post's top-level blocks in a
  `block.body` and turns the old body text into the body's first paragraph. After it, the body is rendered and checked
  like any other value.
- **The SEO rules own image and headline limits.** The starter `post.news` field no longer requires a main image or
  limits the headline to 110 characters. The SEO policy decides whether each warns or blocks, and the SEO panel
  explains it. Author and Date published stay required: no SEO rule covers them.
- **The studio checks the draft.** A check started from ContentDesigner's studio renders with the display *drafts*, so
  a design change shows in the checks before it's published. Publishing still checks against the published displays,
  which is what readers get.
- **Setup happens at startup.** Dev grants (`Access:DevGrants`) are written when the platform starts, so "Act as" can
  list people who haven't signed in yet. Activating Content for a tenant grants its service client
  `dynamicfields.read`, so public renders work without a manual step.

Built beside phase 2, in its own PR: **per-kind address patterns** in Content. News addresses become
`/news/{year}/{month}/{day}/{publicId}`, dated by the first publish; other kinds keep `/{prefix}/{slug}`.

### Wave 5: setup and the pieces others build on

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 5a | Platform | **Startup setup**: dev grants written at startup. A way for a module's activation to grant its **service client** rights in a tenant. | — |
| 5b | DynamicFields | **Starter limits move to the policy** (main image not required, no headline length on `post.news`). **Draft resolve**: `POST /displays/resolve` can return display drafts to callers who may edit displays; never cached. **A body hook in `DynamicFields.Rendering`** that lets a caller post-process rendered rich text (for `Seo.Linking`), skipping headings, links, quotations, captions and code. | — |
| 5c | Content | **Render with drafts** for the studio check: `GET /posts/{id}/render?displays=draft`, for callers who may edit the post, never cached. **The public post carries the linking settings and the post's concepts** (id, labels per language, slug, `sameAs`), so the renderer can link without a second call. Arabic strings for the gate's messages and the history's actions. | — |
| 5d | Module.Seo | **`Seo.Linking`**, the library ([design.md](design.md#keyword-links)): whole-word matches, longest label first, first occurrence only, the policy's limit and `rel`, tag page or first `sameAs`, exceptions. Unit-tested on English and Arabic text. Not yet wired into rendering. The search preview uses the tenant's site address instead of `example.com`. | — |

### Wave 6: the body, links on the page

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 6a | Content | **The body**: post kinds hold one `block.body` (plus lead and related fields). The post page's **body outline** (folding sections, reorder and nest, "Add" offering only the allowed fields) and **tray** of shared contents. **The one-time migration** of posts into `block.body`, old body text as the first paragraph, reversible from a backup table. Content's activation grants its service client `dynamicfields.read`. | 5a, 5b |
| 6b | ContentDesigner | **Displays replace block templates**: a placement picks a display (a **Display** row in Properties); resolution is placement display → field's `default` display → custom node renderer → starter layout. The `items` part becomes **the body** part; the Structure panel shows the body tree. **The one-time migration** of block templates into display drafts (or one placement's overrides). Studio checks pass `displays=draft`. | 5b, 5c |
| 6c | Module.Seo | **Links on the page**: `Seo.Linking` wired through the 5b body hook in every render (Content, the studio, the check). **The link graph** (`links`), kept from publish events. **Cornerstones**. **`seo.related`**, the custom display node (pinned, hidden, then posts sharing concepts). The check uses draft displays when the studio asks. | 5b, 5c, 5d |

### Wave 7: the canvas and suggestions

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 7a | ContentDesigner | **The canvas toolbar and overrides** (tone and color, weight, size, alignment, width, spacing, hide in this view), stored per placement and view; **"Save to display draft"**; the **edit display** mode on a placement; **text formatting** (bold, italic, link) as content edits. | 6b |
| 7b | Module.Seo | **Keyword suggestions**: `IKeywordSuggester` and the cheap sources (text match, used together, section), merging and ranking, `GET /suggestions/{postId}`, dismiss, the panel's list. The rule **"a strong match left out"**. **Link suggestions** (cornerstones first) and the **orphan report**. | 6c |
| 7c | Keywords | **Create a concept from a suggested name**: type, and `sameAs` candidates looked up to confirm. | — |

### Wave 8: the picker, AI, and the whole flow

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 8a | DynamicFields | **"Suggested" chips** in the Keyword and Term pickers, with reasons on hover, from 7b's suggestions. | 7b |
| 8b | Module.Ai | **An `IKeywordSuggester` provider** ("Suggest with AI", on request only), through Module.Ai's job, GPU gate and usage records. New names open 7c's create-concept. | 7b, 7c |
| 8c | Samples | **The whole flow for phase 2**: migrated posts render and check their body; keyword links and related posts on the page, in both languages; a studio design change shows in the checks before publishing; suggestions and AI suggestions; golden files updated. Fixes go back to the owning repo's PR. | 8a, 8b |

### Done means (phase 2)

- Every post has one body; old posts are migrated, and their body text is rendered and counted by the SEO rules.
- Block templates are gone: placements use displays, overrides live on the page, and "Save to display draft" works.
- Rendered pages link each concept once, to its tag page or `sameAs`, never in headings, links, quotes or captions.
- `seo.related` shows related posts; the link graph knows who links where, and the orphan report lists posts nothing
  links to.
- The SEO panel and the pickers suggest concepts with reasons; AI suggests on request.
- A design change in the studio shows in the checks before it's published.

## Phase 3: the site

Phase 3 builds the public site as search engines and readers see it beyond one post ([site-and-crawl.md](site-and-crawl.md)):
every language in its own subfolder, home, section and tag pages, sitemaps, robots and AI crawlers, feeds, redirects
and the primary host, and AMP as a per-tenant option.

### Decisions for phase 3

- **Every language gets a subfolder**: `/{language}/{prefix}/{slug}`, and news at
  `/{language}/news/{year}/{month}/{day}/{publicId}`. Today's addresses and `?lang=` answer **301** to the new ones;
  Content's address history keeps them.
- **Module.Seo builds the crawl files, Site forwards them**: sitemaps, `robots.txt`, `/.well-known/tdmrep.json`,
  `llms.txt` and feeds. Module.Seo answers them at `GET /api/seo/site/{**path}` (anonymous, the tenant from the host
  name), and Site forwards those paths to it. Tenants without Module.Seo keep Site's plain sitemap and `robots.txt`.
- **Site pages use a Site template and list displays.** Site lays out the home, section and tag pages (heading, the
  list, pagination, breadcrumbs); each post in a list is rendered with its kind's list display (`card`, `teaser`,
  `list-item`). Pages designed in the studio come later.
- **Author pages wait for phase 5**, with public author profiles and guest authors in Organization. Until then
  bylines stay as they are, and sitemaps and feeds have no author parts.
- **Already shipped**: the gateway's `X-Robots-Tag` on non-site hosts (Platform #114) and the indexable flag
  (`IEnvironmentIndexing`). Phase 3 makes Site act on the flag.
- **Not in phase 3**: regional editions and the GeoIP banner, Web Stories (phase 5), CDN cache tags and purges
  (phase 4).

### Wave 9: addresses, lists and settings

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 9a | Content | **Language subfolders** for every language and kind (news dated by the first publish); old addresses and `?lang=` resolve as moved (301) through the address history; resolving reads the language from the path. **Public lists**: published posts by language, section term and concept, newest first, paged (`?page=`), each item with what a list, a sitemap and a feed need (title, summary, lead image, dates, its address per language, `noindex`, canonical elsewhere), and with its HTML in a list display when asked (`?display=card`, falling back to the starter layout). The term's or concept's name, slug and description in the language. | — |
| 9b | DynamicFields | **Starter list displays** `card`, `teaser` and `list-item` for every starter post kind: the title as a heading at the level the list gives, the lead image in a ratio crop with `srcset`, the summary and date. **Lists in `DynamicFields.Rendering`**: many posts with one display key, the heading level from the caller; JSON-LD for `CollectionPage`, `ItemList` and `BreadcrumbList`. Golden files for the list displays. | — |
| 9c | Module.Seo | **Site settings in the policy**: the crawler list by group (search, AI answers, AI training, with their defaults) and overrides per crawler, paths kept out, extra lines; the thin-tag threshold; the **tag prefix** (keyword links now point to tag pages); `llms.txt` on or off. In the **publication profile**: AMP on or off, the **primary host** and a host per language. **Manual redirects** (from, to, 301, 302 or 410) with their screen. **Public answers** at `/api/seo/site/…`: `robots.txt` by crawler group, `tdmrep.json`; and for Site: the redirects, the hosts, the AMP setting and the head values (title, description, `noindex`) of the home, section and tag pages. All of them follow the indexable flag. | — |

### Wave 10: the site, sitemaps and feeds

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 10a | Content | **The AMP setting from Module.Seo's publication profile**: the stop-gap in `RenderOptions` goes; without Module.Seo, today's setting stays. | 9c |
| 10b | Module.Seo | **Sitemaps** at `/api/seo/site/…`: `sitemap.xml`, an index of parts by month (split above 50,000 addresses) with `lastmod`, `hreflang` and `x-default`, `image:image`; `sitemap-news.xml` (the last 48 hours, at most 1,000); sections and tags (not thin ones) in their own part; left out: `noindex` posts, posts with a canonical elsewhere, left-out prefixes, untranslated languages. **Feeds**: RSS 2.0 and Atom for the home page, each section and each tag, per language. **`llms.txt`** when on. All from Content's public lists. | 9a, 9c |
| 10c | Site | **Language subfolders**: `/` goes to the default language's home (by the tenant's default, never by IP). **Home, section and tag pages** (`/{language}/`, `/{language}/{term-slug}`, `/{language}/tags/{slug}`) with the Site template and list displays; **pagination** (`?page=2`, each page its own canonical, " – page 2" in the title); **breadcrumbs** on posts and pages, shown and as `BreadcrumbList`; JSON-LD per page (`WebSite` and `NewsMediaOrganization` on the home page, `CollectionPage` and `ItemList`, `about` the concept on tag pages); `<link rel="alternate">` to the feeds. **Forwards** the crawl files to Module.Seo (its plain ones without it). **Redirects and the primary host**: manual redirects, and other site hosts answer 301 to the primary host, from Site's cache. **AMP off**: `/amp/…` answers 301 to the page, no `amphtml`. **Indexable off**: every page `noindex`, `Disallow: /`, a "staging" ribbon. | 9a, 9b, 9c |
| 10d | DynamicFields | **AMP trees hidden** in the Displays tab when the tenant's AMP is off. | 9c |
| 10e | ContentDesigner | **The AMP view hidden** in the studio when the tenant's AMP is off. | 9c |

### Wave 11: the whole flow

| Session | Repo | Builds | Needs |
| --- | --- | --- | --- |
| 11a | Samples | **The whole flow for phase 3**: posts answer at `/{language}/…` and old addresses at 301; home, section and tag pages in both languages with list displays, pagination and breadcrumbs; sitemaps, news sitemap, robots by crawler group, tdmrep and feeds validated; a manual redirect and the primary host; AMP on and off; the indexable flag off. Golden files for the list displays and site pages. Fixes go back to the owning repo's PR. | 10a–10e |

### Done means (phase 3)

- Every post answers at `/{language}/…`; old addresses and `?lang=` answer 301.
- Home, section and tag pages list posts with list displays, page through `?page=`, show breadcrumbs and carry their
  JSON-LD; thin tags are `noindex` and left out of the sitemaps.
- `sitemap.xml`, `sitemap-news.xml`, `robots.txt` (by crawler group, AI training blocked by default), `tdmrep.json` and
  the feeds come from Module.Seo; tenants without it keep Site's plain sitemap and `robots.txt`.
- Manual redirects and the primary host answer 301; keyword links point to tag pages.
- With AMP off, `/amp/…` answers 301, pages have no `amphtml`, and the editors hide the AMP view and trees.
- With the indexable flag off, every page is `noindex`, `robots.txt` disallows everything, and the staging ribbon
  shows.

## After phase 3

Planned in detail when phase 3 is merged. Order and what each needs:

| Step | Builds | Runs beside |
| --- | --- | --- |
| **SEO phase 4** | Workflow and health: `content.edit-seo`, SEO tasks, sign-off, 404 and broken-link reports, IndexNow, CDN. | — |
| **SEO phase 5** | New kinds: live, corrections, sources, authors (Organization: public profiles, guest authors, author pages), video, recipe, event, fact check; then stories and the studio's story mode. | — |
| **SEO phase 6** | Search Console and Bing, reports, refresh tasks, topic research; regional editions and the GeoIP banner. | — |
| **SEO phase 7** | Migration tool; export to the cloud Readers service. | — |
