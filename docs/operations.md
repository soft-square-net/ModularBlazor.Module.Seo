# Operations (design)

Status: **proposal**, part of the Module.Seo design ([design.md](design.md)). How SEO work runs day to day: linking,
tasks, monitoring, data from search engines, reports, topic research, migration and testing.

## Contents

1. [Internal linking](#internal-linking)
2. [SEO workflow](#seo-workflow)
3. [Health monitoring](#health-monitoring)
4. [Search Console](#search-console)
5. [Reports](#reports)
6. [Topic research](#topic-research)
7. [Migration from an old site](#migration-from-an-old-site)
8. [Validation and testing](#validation-and-testing)

## Internal linking

- **The link graph**: on publish, Module.Seo reads the links in the rendered page and keeps which post links to which
  (`links` table). The "no internal link" rule and the reports below use it.
- **Link suggestions while writing**: select words in rich text and "Link to…" lists published posts, ranked by shared
  concepts, a headline that matches the selection, **cornerstone** posts first, and recency. Inserting a link is an
  ordinary content edit.
- **Cornerstone posts**: an SEO value (`cornerstone`) the editor sets. A post about a concept that has a cornerstone
  post and doesn't link to it gets a warning.
- **Related posts**: Module.Seo registers a custom display node, **`seo.related`** (with the displays' assembly
  attribute), that renders posts sharing concepts and section with this one, newest first. Editors pin or remove items
  per post (`relatedPinned`, `relatedHidden` SEO values). Designers place it like any node.
- **Orphan report**: published posts no other post links to, newest first, each with "posts that could link here".
- **Link budget**: keyword links and manual links share the policy's limit per post; manual links win.

## SEO workflow

- **`content.edit-seo`** (Content): change only a post's `seo` values and slug on a published post, without full edit
  rights. Content gains permissions per field group for it ([dependencies.md](dependencies.md)).
- **SEO tasks**: warnings and blocks found on **published** posts raise `seo.issue-found.v1`; the platform's workflow
  turns them into tasks in My work and on the NewsRoom board, assigned to the post's owner or an SEO unit (policy). A
  task closes itself when a re-check passes.
- **Refresh tasks**: with Search Console connected, a post losing more than X% of its clicks over 28 days, or an
  evergreen post older than N months, gets a "refresh" task.
- **SEO sign-off**, per post kind in the policy:
  - **none**;
  - **checks only** (the `IPublishCheck` gate);
  - **human sign-off**: an "SEO review" step in the publish workflow, done by members with **`seo.review`**.

## Health monitoring

- **Broken links**: internal links are checked against Content's addresses at once; external links weekly, with
  throttled HEAD requests (a setting, since it needs outbound internet). Found ones show on a report and as a warning
  on the post (and as a task when published).
- **404 report**: Site counts the paths it answers 404 for (path and count, no IP or user agent). Module.Seo suggests
  a target (an old address, the nearest slug); one click makes a manual redirect.
- **Heavy and slow pages**: Site records render time and page weight (HTML and images) per post; the heaviest are
  listed with what weighs most.
- **Indexed on the wrong host**: from Search Console, addresses indexed on a non-site host
  ([site-and-crawl.md](site-and-crawl.md)).

## Search Console

A later phase, **off by default on-premises** (it needs outbound internet).

- **Connection** per tenant through Google OAuth by a site owner, and Bing Webmaster Tools likewise; credentials are
  stored encrypted, like Module.Ai's provider keys.
- **Daily import**: clicks, impressions, CTR and position by page and query, kept 16 months; index status per post
  through the URL Inspection API, within its quota.
- **In the SEO panel**, for a published post: clicks, top queries, index status (or why it isn't indexed), and what
  URL Inspection found about its rich results.
- **Feeding back**: the queries a post ranks for are a keyword suggestion source (`seo.queries`) and a hint for AI
  title rewrites (Module.Ai, on request).

## Reports

A dashboard in Module.Seo:

- organic clicks and impressions over time, by section, author, post kind and language;
- index coverage, and **time to index** for news (publish to first impression);
- **Core Web Vitals** from Chrome's field data (the CrUX API, with a key);
- SEO issues opened and closed over time; open tasks;
- top and declining posts, orphans, broken links, 404s, heavy pages.

Who sees what: **`seo.reports`** holders see everything; authors see their own posts' figures in My work; desk
editors see their sections. CSV export. Pageview analytics (visits, readers) are not SEO and stay out of Module.Seo
(an analytics tool may come later), which keeps cookies and personal data out of it.

## Topic research

- **Sources** are providers of a contract, **`ITrendSource`**:
  - our own Search Console: rising queries, and queries with many impressions where we have no good post (gaps);
  - **Wikipedia page views** (free): a spike on a concept's Wikipedia page (from its `sameAs`) is a "trending now"
    signal tied to our own concept;
  - Google Trends, through Google's Trends API where the tenant has access;
  - paid SEO tools (competitors, search volumes) as optional providers later.
- **A Trends panel on the NewsRoom board**: rising topics, each with our concept, how many posts we have and when the
  last one ran; "Create assignment" opens a NewsRoom assignment; "Suggest angles" asks Module.Ai (on request).
- **In the SEO panel**: the post's queries and related rising ones.

## Migration from an old site

- **Mapping**: upload the old URLs (from the old sitemap, a crawl or Search Console's top pages). Module.Seo matches
  them to imported posts by a stored `legacyUrl` or legacy id, then by slug and title, and shows matched, unsure and
  missing ones for review.
- **Pattern redirects**: rules such as `/article/{id}/{any}` → the post imported with that legacy id, instead of one
  redirect each; all 301 and permanent.
- **Before the switch**: a comparison of the old and new top pages (title, description, canonical, headings,
  JSON-LD), with differences flagged.
- **After the switch**: coverage (the share of old URLs that answer 200 or 301) and the 404 report, watched daily for
  the first weeks.

## Validation and testing

- **JSON-LD tests**: output checked against the schema.org vocabulary and against Google's required and recommended
  properties per rich-result type (kept as test data, also used by the "rich result incomplete" rule).
- **Golden files**: sample posts rendered with the starter displays, in every device and language; tests compare the
  SEO facts (one `<h1>`, heading order, image attributes, head tags, `hreflang`, canonical, JSON-LD) with stored files,
  so every change shows in its PR.
- **AMP and Web Stories**: the official AMP validator runs in CI on sample pages.
- **In the product**: "Validate" in the SEO panel runs the same checks; for published posts, Search Console's URL
  Inspection reports what Google found.
