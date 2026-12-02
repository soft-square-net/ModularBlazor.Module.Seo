# Module.Seo (design)

Status: **proposal**, for review. Nothing here is built yet. It goes with the displays proposal
(Module.DynamicFields, `docs/displays.md`), which sets the SEO roles, heading levels from the outline and JSON-LD.

## Contents

1. [What it owns](#what-it-owns)
2. [Where it runs](#where-it-runs) and [Hosts](#hosts)
3. [The SEO policy](#the-seo-policy)
4. [Checks](#checks)
5. [Publishing and the check](#publishing-and-the-check)
6. [A post's SEO values](#a-posts-seo-values)
7. [Keyword links](#keyword-links) and [Keyword suggestions](#keyword-suggestions)
8. [Sitemaps and robots.txt](#sitemaps-and-robotstxt)
9. [Redirects](#redirects)
10. [IndexNow](#indexnow)
11. [The cloud Readers service](#the-cloud-readers-service)
12. [API, events, permissions](#api-events-permissions)
13. [Screens](#screens)
14. [Data](#data)
15. [Phases](#phases)
16. [Open points](#open-points)

More of the design, in their own documents:

- [page-rules.md](page-rules.md): images, title, description and social cards, body, URL and slug, translations,
  authors and trust, news, live and corrections, video, rich results, the paywall hook, the starter policy;
- [site-and-crawl.md](site-and-crawl.md): languages and regions, site pages, the publication profile, robots and AI
  crawlers, sitemaps, feeds, Web Stories, AMP, environments and leaks, caching and CDN;
- [operations.md](operations.md): internal linking, the SEO workflow, health monitoring, Search Console, reports,
  topic research, migration, validation and testing;
- [dependencies.md](dependencies.md): what the platform and other modules need to change.
- [rollout.md](rollout.md): the build order, phase 1 in waves.

## What it owns

| Module.Seo | Others keep |
| --- | --- |
| The tenant's **SEO policy** | DynamicFields: SEO roles in `SchemaOrgCatalog`, display checks, JSON-LD |
| **Checks** on a post and its rendered page, and the rules other modules add | The renderer (`DynamicFields.Rendering`): applies the roles, writes the page's head |
| **Keyword links** (`Seo.Linking`, a library the renderer calls) | Content: the post, its `seo` values, its addresses, publishing |
| **Keyword suggestions**, merged from its own sources and Module.Ai's (`IKeywordSuggester`) | Module.Ai: AI suggestions; Keywords: creating concepts |
| **Sitemaps** (with Google News and images) and **robots.txt** | Site: pages of posts; it forwards the SEO paths to this module |
| **Manual redirects**: ones editors add, for paths that aren't posts | Content: address history and the 301 / 410 of posts (automatic redirects) |
| **IndexNow** pings on publish, change and takedown | Keywords and Taxonomies: concepts, labels, slugs, `sameAs` |
| A **publish check** provider (the platform's `IPublishCheck`) | Content: asking every provider before publishing, and the override |

Without Module.Seo installed, nothing is checked or blocked, and Site keeps serving its own sitemap, robots.txt and
301s as it does today.

## Where it runs

On-premises, with the newsroom, like the other runtime modules (schema `seo`, one migration set per database engine,
Ardalis Clean Architecture from ModuleTemplate). It reads only published data from Content, as Site does, and consumes
Content's events through the outbox.

Site's host names reach it through Site: Site forwards these paths to Module.Seo (`/api/seo/web/{path}`), with the
tenant chosen by the host name as today:

| Path | Answer |
| --- | --- |
| `/robots.txt` | From the policy |
| `/sitemap.xml`, `/sitemap-*.xml` | The sitemap index and its parts |
| `/sitemap-news.xml` | The Google News sitemap |
| `/{indexnow-key}.txt` | The IndexNow key |

Manual redirects don't need a call per request: Site keeps the tenant's manual redirects in its cache (refreshed on
`seo.redirects-changed.v1`) and applies them to paths it has no post for, so bot scans of unknown paths never reach
Module.Seo.

## Hosts

A tenant may have several site host names. One is the **primary host** (per tenant, or per language when languages
have their own host), set in the policy:

- canonical URLs, sitemaps, `hreflang` and IndexNow use only the primary host;
- requests on the other hosts get a **301** to the same path on the primary host (Site does it, from the policy in its
  cache);
- without a primary host set, the tenant's first host is primary.

## The SEO policy

One per tenant, edited on the policy page (permission `seo.policy`).

- **Rules**: each built-in or added rule is **off**, a **warning**, or **blocks publishing**, with its limits
  (characters, words, links). The starter policy blocks only a missing alternative text, headline or description.
- **Keyword links**: on or off, links per post, which concepts (keywords, about, mentions), `rel` for external links.
- **Robots**: paths to keep out, crawlers to treat apart (for example AI crawlers), extra lines.
- **Sitemaps**: post prefixes to leave out, a Google News sitemap on or off (and the publication name per language),
  image entries on or off.
- **Hosts**: the primary host (per tenant, or per language).
- **IndexNow**: on or off (off by default on-premises, which needs outbound internet for it).

Changes are versioned (who and when), so a check names the policy version it used.

## Checks

`POST /api/seo/check` takes a post (id, version, culture). Content's SEO panel and the ContentDesigner studio call it;
Content's publish step reaches it through the publish check contract.
Checks run **when the post is saved, before publishing, and on "Validate"** in the SEO panel, not while the editor
types.

**Module.Seo renders the page itself** with `DynamicFields.Rendering`, in the site's order (the post's own design,
its kind's template, the kind's Full display, the starter layout), drafts included when the caller may see them. So
callers send no HTML, and the page rules see what readers would get. It answers findings:

```json
{
  "policyVersion": 7,
  "post": { "id": "…", "version": 12, "culture": "ar" },
  "passed": false,
  "findings": [
    { "rule": "image-alt", "level": "blocks", "where": { "content": "…", "property": "image" },
      "message": "This image has no alternative text.", "fix": "Add alternative text in the image block." },
    { "rule": "headline-length", "level": "warning", "where": { "property": "headline" },
      "message": "The headline has 74 characters; aim for 60 or fewer." }
  ]
}
```

### Built-in rules

| Rule | Starter policy |
| --- | --- |
| An image without alternative text | Blocks |
| No headline, or no description | Blocks |
| Headline longer than 60 characters (110 for Google News) | Warning |
| Description shorter than 50 or longer than 160 characters | Warning |
| None of the post's keywords in the headline or description | Warning |
| A strong match left out: a concept in the headline, or several times in the body, that isn't on the post | Warning |
| No internal link in the body | Warning |
| Body text under N words | Warning |
| A link whose text is empty or only "here" / "more" | Warning |
| A translation without its own headline and description | Warning |
| The page has more or fewer than one `<h1>`, or skipped heading levels | Warning |
| `noindex` on a post in a news section | Warning |

### Rules from other modules

A module adds rules with an assembly attribute, like display nodes:

```csharp
[assembly: SeoRule("readability", typeof(ReadabilityRule), Title = "Readability", DefaultLevel = SeoLevel.Warning)]
```

A rule gets the post's values, its rendered page and the policy's limits for it, and returns findings. For example,
Module.Ai could add readability and suggest a headline or description. A rule the policy names but no module provides
is shown as unavailable and skipped.

## Publishing and the check

Content doesn't know Module.Seo. The platform gets a **publish check contract**, which any module can provide:

```csharp
public interface IPublishCheck
{
    string Key { get; }                       // "seo", "ai.readability", "legal", ...
    Task<PublishCheckResult> CheckAsync(PublishCheckRequest request, CancellationToken ct);
}
// PublishCheckRequest: tenant, post id, version, cultures. PublishCheckResult: passed, findings (level, message, where).
```

Providers are found the way the platform finds other module contributions (in process, or over HTTP for a module
in another service). Before publishing a version, Content's publish step asks every provider:

1. Module.Seo answers from a **stored check** of this exact post version and policy version when it has one;
   otherwise it checks now. A finding at "blocks" stops publishing and is shown on the desk.
2. If a provider **doesn't answer**, publishing **waits** and says which check is missing.
3. Content owns the override: a member with **`content.publish-override`** (the desk) may publish anyway. The
   override is recorded with the missing or failed checks, and Module.Seo checks the post as soon as it can.

Checks are stored per post version, culture and policy version, so the SEO panel and the publish step don't repeat
work. Module.Ai or a legal review can later add their own providers the same way.

## A post's SEO values

They stay **on the post**, in its `seo` group of values (DynamicFields), translated and versioned with it. Module.Seo
stores no post data. The starter posts get:

| Value | Kind | Use |
| --- | --- | --- |
| `description` | Text | Already there: meta description, `og:description` |
| `keywords` | Keyword | Already there |
| `seoTitle` | Text, optional | `<title>` instead of the headline |
| `ogTitle`, `ogDescription`, `ogImage` | Text, Text, Asset, optional | The Open Graph set (Facebook, LinkedIn, WhatsApp, Telegram); falls back to the SEO title, description and lead image |
| `xTitle`, `xDescription`, `xImage` | Text, Text, Asset, optional | The X card set; falls back to the Open Graph set |
| `noindex` | Boolean | `robots` meta, and left out of sitemaps |
| `canonical` | Url, optional | When the post copies another page |
| `keywordLinks` | Boolean, default yes | Turns keyword links off for this post |
| `keywordLinkExceptions` | Text, multiple | Concepts not to link here (ids) |
| `cornerstone` | Boolean | A cornerstone post for its concepts ([operations.md](operations.md)) |
| `relatedPinned`, `relatedHidden` | Post references, multiple | Items pinned to or removed from `seo.related` |

## Keyword links

`Seo.Linking` is a library the renderer calls with the rendered body, the post's culture and its concepts (id, labels
in that language with alternative labels, slug, `sameAs`). It returns the body with links:

- whole-word matches of the labels, longest label first;
- **only the first occurrence** of each concept, up to the policy's number per post;
- never inside a heading, a link, a quotation, a caption or code;
- target: the concept's **tag page** (from its slug and the tenant's tag prefix); without tag pages, its **first
  `sameAs`** link, with the policy's `rel`;
- the `keyword-link` style class;
- skipped for concepts in `keywordLinkExceptions`, or when `keywordLinks` is off.

It runs at render time, so links follow concept changes. The ContentDesigner render, Site's default template and the
Readers service use the same library, so every page links the same way. The policy's linking settings reach it with
the post (Content's public post carries them).

## Keyword suggestions

Module.Seo suggests the concepts a post should carry. It **gathers** suggestions from several sources, **merges and
ranks** them, and says why each one is there. It never applies one by itself: the editor adds what they want.

### Sources

Sources are providers of a platform contract, like publish checks:

```csharp
public interface IKeywordSuggester
{
    string Key { get; }                    // "seo.text", "seo.together", "seo.section", "ai", ...
    bool OnRequestOnly { get; }            // true: runs only when the editor asks (AI)
    Task<IReadOnlyList<KeywordSuggestion>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct);
}
// KeywordSuggestion: concept id or a new name, score (0..1), reasons, fits ("about", "mentions", "keywords").
```

| Source | Provider | How |
| --- | --- | --- |
| **Text match** | Module.Seo | The tenant's concepts whose labels or alternative labels appear in the post's language, with the keyword-link matcher. Weighted by place (headline > description > first paragraph > body) and count |
| **Used together** | Module.Seo | Concepts that often appear with the ones already chosen, from the tenant's published posts (Seo's address index keeps each post's concepts) |
| **Section** | Module.Seo | Concepts often used in the post's section (taxonomy term) |
| **AI** | Module.Ai | The model reads the post and proposes names, as its SEO capability does today (`keywordLabels`); names are matched to concepts where they can be, otherwise offered as new |

### Merging and ranking

- The same concept from several sources is one suggestion, with every reason and a higher score.
- Concepts already on the post, and those the editor dismissed on this post, are left out.
- **Fits**: the concept matched in the headline and first paragraph, or the AI's main subject, fits `about`; other
  people, places and organizations fit `mentions`; the rest fit `keywords`.
- At most a dozen are shown, best first.

### When

- **On save**, the cheap sources (text match, used together, section) run again; the result is stored per post
  version and culture.
- **AI runs only on request**: "Suggest with AI" in the SEO panel or the picker. It goes through Module.Ai's job, GPU
  gate, policies and usage records, as today.

### Where the editor sees them

- **The Keyword picker** (DynamicFields' Keyword and Term values): "Suggested" chips above the search, each with its
  reasons on hover. One click adds the concept to that value. The picker already takes suggested names; it gets
  concepts with reasons instead.
- **The SEO panel**: the same list, grouped by the value they fit, with "Add" and "Dismiss".
- **New names** (from AI, never from text match) are marked "new". One click opens Keywords' create concept, with the
  name, a type guessed by the AI, and `sameAs` candidates looked up (for example on Wikidata) to confirm. It needs the
  Keywords permission to create concepts; without it the editor can copy the name and ask.

### The check uses them

The rule "a strong match left out" warns when a concept matched in the headline, or several times in the body, isn't
on the post ("*Cairo* appears 5 times but isn't a keyword"). Like any rule, the policy sets its level.

## Sitemaps and robots.txt

Module.Seo keeps its own **index of published addresses**, fed by Content's events (published, address changed, taken
down) and checked against Content's public API on a schedule:

- `/sitemap.xml`: an index of parts by month of publishing (a month above 50,000 addresses, Google's limit, is split),
  on the primary host, with `lastmod`, `hreflang` alternates (and `x-default`) and, when on, the lead image
  (`image:image`).
- `/sitemap-news.xml`: posts published in the last 48 hours (at most 1,000), with the tenant's publication name (from
  the tenant, translated) and the post's language, for Google News.
- Posts with `noindex`, a `canonical` elsewhere, or a left-out prefix are not listed.
- `/robots.txt`: from the policy, naming the sitemaps.

Site's own sitemap and robots.txt stay as the fallback when Module.Seo isn't installed.

## Redirects

- **Posts' own redirects stay in Content**: its address history, and Site's 301 when an address moved and 410 when a
  post is taken down, as today. One source, so they can't disagree.
- **Manual redirects** are Module.Seo's: editors with `seo.redirects` add, change and remove them (from, to, 301 or
  302, until when) for paths that aren't posts (old sites, campaigns, renamed sections).
- On save, Module.Seo refuses loops, chains longer than one step (it offers to point straight at the end), and a
  "from" that is a live post's address.
- Site applies them from its cache only to paths it has no post for, so a manual redirect never hides a live post.

## IndexNow

When the policy turns it on, Module.Seo pings IndexNow on publish, change and takedown for the post's addresses on
the primary host (batched, at most once a minute). The key is per tenant and served at `/{key}.txt` on the site hosts. Pings
are logged, and failures retried a few times.

## The cloud Readers service

The newsroom takes no requests from the public when sites are served by the cloud Readers service. There, Module.Seo
can't answer the SEO paths itself, so **Module.Readers exports** what it produces: the sitemap entries, robots.txt and
redirects, through the same one-way path as posts. The Readers service serves them and sends the IndexNow pings for its
hosts. The details belong to the Readers service's own design.

## API, events, permissions

| Route (under `/api/seo`) | Use | Permission |
| --- | --- | --- |
| `GET /policy`, `PUT /policy` | Read, change the policy | read: any member; change: `seo.policy` |
| `POST /check` | Check a post (stored per version) | the right to read the post |
| `GET /checks/{postId}` | The post's stored checks | the right to read the post |
| `GET /redirects`, `POST`, `PUT /{id}`, `DELETE /{id}` | Manual redirects | `seo.redirects` |
| `GET /rules` | The rules that exist (built-in and added) | any member |
| `GET /suggestions/{postId}?culture=` | The stored keyword suggestions (cheap sources) | the right to read the post |
| `POST /suggestions/{postId}/ai` | Ask the AI source too (through Module.Ai) | the right to edit the post, and `ai.use` |
| `POST /suggestions/{postId}/dismiss` | Dismiss a suggestion on this post | the right to edit the post |
| `GET /web/{path}` | Robots, sitemaps, IndexNow key, for Site | anonymous, tenant from the host |
| `GET /web/redirects`, `GET /web/hosts` | Manual redirects and the primary host, for Site's cache | anonymous, tenant from the host |

Consumed: Content's post published, address changed and taken down events; Keywords' concept changed (for linking
caches). Raised: `seo.check-completed.v1`, `seo.policy-changed.v1` (renderers and Module.Readers refresh),
`seo.redirects-changed.v1` (Site refreshes its cache).

Also raised: `seo.issue-found.v1` (tasks, see [operations.md](operations.md)).

Permissions: `seo.policy`, `seo.redirects`, `seo.review` (SEO sign-off), `seo.reports`, `seo.migration`. Content's:
`content.publish-override`, `content.edit-seo`.

Routes for the other documents (link suggestions, the orphan and health reports, Search Console, trends, migration)
follow the same pattern and are listed when each phase is designed in detail.

## Screens

- **SEO policy**: the rules with their levels and limits, keyword links, robots and AI crawlers, sitemaps, the
  publication profile, hosts and languages, AMP, sign-off per post kind, task routing.
- **Redirects**: a list to search, add, change and remove, with pattern redirects.
- **Reports**: the dashboard, orphans, broken links, 404s, heavy pages ([operations.md](operations.md)).
- **Migration**: mapping, review, comparison, coverage.
- **SEO panel**: a component Content's post editor and the ContentDesigner studio show. It lists the findings for the
  current language, jumps to the place of each, and re-checks on save.
- English and Arabic, like the other modules.

## Data

| Table | Holds |
| --- | --- |
| `policies` | The tenant's policy, versioned (JSON plus who and when) |
| `checks` | Post id, version, culture, policy version, passed, findings (JSON), when |
| `addresses` | Published addresses: post id, culture, path, `lastmod`, alternates, news flag, image, excluded |
| `post_concepts` | Each published post's concepts and section (for "used together" and "section") |
| `suggestions` | Post id, version, culture, suggestions (JSON), dismissed concepts |
| `redirects` | Manual redirects: from, to, status, until, who |
| `indexnow_pings` | Host, addresses, when, answer |
| `links` | The link graph: from post, to post or URL, anchor text, internal or external, last checked, status |
| `not_found` | 404 paths and counts per day (from Site) |
| `page_stats` | Render time and page weight per post (from Site) |
| `search_stats` | Search Console: page, query, day, clicks, impressions, position (16 months) |
| `index_status` | URL Inspection results per address |
| `trends` | Topics from the trend sources, with their concept and score |
| `migrations` | Uploaded old URLs, their matches and review state |

## Phases

Each phase depends on the changes listed for it in [dependencies.md](dependencies.md). The build order is in
[rollout.md](rollout.md).

1. **The gate and the checks**: `IPublishCheck` and `content.publish-override`; the policy, the publication profile,
   the built-in page rules ([page-rules.md](page-rules.md)) with rendering by `DynamicFields.Rendering`, and the SEO
   panel. Storage renditions and focal points, the starter `seo` values.
2. **Links and suggestions**: keyword links (`Seo.Linking`), the link graph, link suggestions, cornerstones,
   `seo.related`; keyword suggestions (`IKeywordSuggester`, the cheap sources, the picker chips), then Module.Ai.
3. **The site**: language subfolders, sitemaps (news, images, video), robots and AI crawlers, TDMRep, manual and
   pattern redirects, the primary host, site pages (home, section, tag, author), breadcrumbs, feeds; the gateway
   header and the indexable flag; AMP optional.
4. **Workflow and health**: `content.edit-seo`, SEO tasks, sign-off, the 404, broken-link and heavy-page reports,
   IndexNow, cache tags and `ICdnPurger`.
5. **New kinds**: `post.live`, corrections, sources and authors (Organization), video key moments and captions,
   `post.recipe`, `post.event`, `post.fact-check`; then `post.story` with the studio's story mode.
6. **Search engines' data**: Search Console and Bing, reports, refresh tasks, query suggestions; topic research and
   the Trends panel.
7. **Migration and the cloud**: the migration tool; export to the cloud Readers service.

Validation and golden-file tests ([operations.md](operations.md)) grow with every phase.

## Open points

- The exact limits in the starter policy, per language (Arabic headlines run longer in characters).
- ~~How Content's public post carries the linking settings and the concepts~~: one call; the public post carries
  both ([rollout.md](rollout.md), wave 5c).
- Podcasts (`post.podcast`, RSS per series), a later design; pageview analytics, outside Module.Seo.
