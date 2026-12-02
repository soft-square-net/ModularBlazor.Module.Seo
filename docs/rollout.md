# Rollout (plan)

Status: **proposal**, part of the Module.Seo design ([design.md](design.md)). How the SEO design and the displays
design (DynamicFields `docs/displays.md`) get built: phase 1 in detail, the rest as an outline to detail later.

## Contents

1. [Decisions](#decisions)
2. [How each wave runs](#how-each-wave-runs)
3. [Phase 1 in waves](#phase-1-in-waves)
4. [Done means](#done-means)
5. [After phase 1](#after-phase-1)

## Decisions

- **Displays come first.** Module.Seo checks read the rendered page, so the displays renderer
  (`DynamicFields.Rendering`) and the display model are built before Module.Seo's checks.
- **Checks run on save and before publishing**, plus a "Validate" button in the SEO panel. They don't re-run while
  the editor types.
- **The design PRs are merged before building starts**: Module.Seo `docs/design` (#1) and DynamicFields
  `docs/displays` (#20). Build sessions start from `main`.
- **Phase 1 is planned in detail**; phases 2–7 are an outline, planned in detail when phase 1 is done.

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

## After phase 1

Planned in detail when phase 1 is merged. Order and what each needs:

| Step | Builds | Runs beside |
| --- | --- | --- |
| **Displays D2** | ContentDesigner: displays replace block templates, the canvas toolbar overrides, "Save to display draft"; the body tree; the one-time migration of posts (`block.body`) and templates (display drafts). Content's body outline and tray. | SEO phase 2 |
| **SEO phase 2** | Keyword links (`Seo.Linking`), the link graph, link suggestions, cornerstones, `seo.related`; keyword suggestions, then the Module.Ai provider. | Displays D2 |
| **SEO phase 3** | The site: language subfolders, sitemaps, robots and AI crawlers, redirects, primary host, site pages, feeds; gateway header; AMP optional. | — |
| **SEO phase 4** | Workflow and health: `content.edit-seo`, SEO tasks, sign-off, 404 and broken-link reports, IndexNow, CDN. | — |
| **SEO phase 5** | New kinds: live, corrections, sources, authors (Organization), video, recipe, event, fact check; then stories and the studio's story mode. | — |
| **SEO phase 6** | Search Console and Bing, reports, refresh tasks, topic research. | — |
| **SEO phase 7** | Migration tool; export to the cloud Readers service. | — |
