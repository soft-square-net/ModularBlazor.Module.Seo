# Rollout (plan)

Status: **phase 1 built and merged; phase 2 proposed**, part of the Module.Seo design ([design.md](design.md)). How
the SEO design and the displays design (DynamicFields `docs/displays.md`) get built: phases 1 and 2 in detail, the rest
as an outline to detail later.

## Contents

1. [Decisions](#decisions)
2. [How each wave runs](#how-each-wave-runs)
3. [Phase 1 in waves](#phase-1-in-waves)
4. [Done means](#done-means)
5. [Phase 2: the body, links and suggestions](#phase-2-the-body-links-and-suggestions)
6. [After phase 2](#after-phase-2)

## Decisions

- **Displays come first.** Module.Seo checks read the rendered page, so the displays renderer
  (`DynamicFields.Rendering`) and the display model are built before Module.Seo's checks.
- **Checks run on save and before publishing**, plus a "Validate" button in the SEO panel. They don't re-run while
  the editor types.
- **The design PRs are merged before building starts**: Module.Seo `docs/design` (#1) and DynamicFields
  `docs/displays` (#20). Build sessions start from `main`.
- **Each phase is planned in detail when the one before it is merged.** Phases 1 and 2 are detailed here; phases 3–7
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

## After phase 2

Planned in detail when phase 2 is merged. Order and what each needs:

| Step | Builds | Runs beside |
| --- | --- | --- |
| **SEO phase 3** | The site: language subfolders, sitemaps, robots and AI crawlers, redirects, primary host, site pages, feeds; AMP optional (the gateway header shipped in Platform #114). | — |
| **SEO phase 4** | Workflow and health: `content.edit-seo`, SEO tasks, sign-off, 404 and broken-link reports, IndexNow, CDN. | — |
| **SEO phase 5** | New kinds: live, corrections, sources, authors (Organization), video, recipe, event, fact check; then stories and the studio's story mode. | — |
| **SEO phase 6** | Search Console and Bing, reports, refresh tasks, topic research. | — |
| **SEO phase 7** | Migration tool; export to the cloud Readers service. | — |
