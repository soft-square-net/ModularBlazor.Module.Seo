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
7. [Keyword links](#keyword-links)
8. [Sitemaps and robots.txt](#sitemaps-and-robotstxt)
9. [Redirects](#redirects)
10. [IndexNow](#indexnow)
11. [The cloud Readers service](#the-cloud-readers-service)
12. [API, events, permissions](#api-events-permissions)
13. [Screens](#screens)
14. [Data](#data)
15. [Phases](#phases)
16. [Open points](#open-points)

## What it owns

| Module.Seo | Others keep |
| --- | --- |
| The tenant's **SEO policy** | DynamicFields: SEO roles in `SchemaOrgCatalog`, display checks, JSON-LD |
| **Checks** on a post and its rendered page, and the rules other modules add | The renderer (`DynamicFields.Rendering`): applies the roles, writes the page's head |
| **Keyword links** (`Seo.Linking`, a library the renderer calls) | Content: the post, its `seo` values, its addresses, publishing |
| **Sitemaps** (with Google News and images) and **robots.txt** | Site: pages of posts; it forwards the SEO paths to this module |
| **Redirects**: automatic when an address changes, and ones editors add | Keywords and Taxonomies: concepts, labels, slugs, `sameAs` |
| **IndexNow** pings on publish, change and takedown | |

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
| any path Site has no post for | A redirect (301, 302, 410) if one matches; else Site answers 404 |

## The SEO policy

One per tenant, edited on the policy page (permission `seo.policy`).

- **Rules**: each built-in or added rule is **off**, a **warning**, or **blocks publishing**, with its limits
  (characters, words, links). The starter policy blocks only a missing alternative text, headline or description.
- **Keyword links**: on or off, links per post, which concepts (keywords, about, mentions), `rel` for external links.
- **Robots**: paths to keep out, crawlers to treat apart (for example AI crawlers), extra lines.
- **Sitemaps**: post prefixes to leave out, a Google News sitemap on or off (and the publication name per language),
  image entries on or off.
- **Redirects**: keep automatic redirects for N years (default: always); 410 or 404 for posts taken down.

Changes are versioned (who and when), so a check names the policy version it used.

## Checks

`POST /api/seo/check` takes a post (public id or id, version, culture) and, optionally, its rendered page. Content's SEO
panel, the ContentDesigner studio and Content's publish step call it. It answers findings:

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
| No internal link in the body | Warning |
| Body text under N words | Warning |
| A link whose text is empty or only "here" / "more" | Warning |
| A translation without its own headline and description | Warning |
| The page has more or fewer than one `<h1>`, or skipped heading levels (only with a rendered page) | Warning |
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

Content's publish step asks Module.Seo before it publishes a version:

1. A **stored check** of this exact post version and the current policy version is used if there is one.
2. Otherwise it calls `POST /api/seo/check`. A finding at "blocks" stops publishing and is shown on the desk.
3. If Module.Seo is installed but **doesn't answer**, publishing **waits** and says why. A member with
   **`seo.override`** (the desk) may publish anyway; the post is checked as soon as Module.Seo answers, and the
   override is recorded.

Checks are stored per post version, culture and policy version, so the SEO panel and the publish step don't repeat
work.

## A post's SEO values

They stay **on the post**, in its `seo` group of values (DynamicFields), translated and versioned with it. Module.Seo
stores no post data. The starter posts get:

| Value | Kind | Use |
| --- | --- | --- |
| `description` | Text | Already there: meta description, `og:description` |
| `keywords` | Keyword | Already there |
| `seoTitle` | Text, optional | `<title>` and `og:title` instead of the headline |
| `socialImage` | Asset, optional | `og:image` instead of the lead image |
| `noindex` | Boolean | `robots` meta, and left out of sitemaps |
| `canonical` | Url, optional | When the post copies another page |
| `keywordLinks` | Boolean, default yes | Turns keyword links off for this post |
| `keywordLinkExceptions` | Text, multiple | Concepts not to link here (ids) |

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

## Sitemaps and robots.txt

Module.Seo keeps its own **index of published addresses**, fed by Content's events (published, address changed, taken
down) and checked against Content's public API on a schedule:

- `/sitemap.xml`: an index of parts of up to 10,000 addresses each (by month of publishing), with `lastmod`,
  `hreflang` alternates (and `x-default`) and, when on, the lead image (`image:image`).
- `/sitemap-news.xml`: posts published in the last 48 hours (at most 1,000), with the publication's name and language,
  for Google News.
- Posts with `noindex`, a `canonical` elsewhere, or a left-out prefix are not listed.
- `/robots.txt`: from the policy, naming the sitemaps.

Site's own sitemap and robots.txt stay as the fallback when Module.Seo isn't installed.

## Redirects

- **Automatic**: when Content changes a post's address, Module.Seo adds a 301 from the old address to the new one, and
  keeps chains short (A → B → C becomes A → C).
- **Taken down**: 410 (or 404, by the policy) for a post's addresses.
- **Manual**: editors with `seo.redirects` add, change and remove redirects (from, to, 301 or 302, until when), with
  a check against loops.
- Site asks Module.Seo only for paths it has no post for, so redirects never hide a live post.

## IndexNow

On publish, change and takedown, Module.Seo pings IndexNow for the post's addresses on each of the tenant's site hosts
(batched, at most once a minute per host). The key is per tenant and served at `/{key}.txt` on the site hosts. Pings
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
| `GET /web/{path}` | Robots, sitemaps, IndexNow key, redirects, for Site | anonymous, tenant from the host |

Consumed: Content's post published, address changed and taken down events; Keywords' concept changed (for linking
caches). Raised: `seo.check-completed.v1`, `seo.policy-changed.v1` (renderers and Module.Readers refresh).

Permissions: `seo.policy`, `seo.redirects`, `seo.override`.

## Screens

- **SEO policy**: the rules with their levels and limits, keyword links, robots, sitemaps, redirects settings.
- **Redirects**: a list to search, add, change and remove; the automatic ones shown apart.
- **SEO panel**: a component Content's post editor and the ContentDesigner studio show. It lists the findings for the
  current language, jumps to the place of each, and re-checks on save.
- English and Arabic, like the other modules.

## Data

| Table | Holds |
| --- | --- |
| `policies` | The tenant's policy, versioned (JSON plus who and when) |
| `checks` | Post id, version, culture, policy version, passed, findings (JSON), when |
| `addresses` | Published addresses: post id, culture, path, `lastmod`, alternates, news flag, image, excluded |
| `redirects` | From, to, status, automatic or manual, until, who |
| `indexnow_pings` | Host, addresses, when, answer |

## Phases

1. Policy, built-in checks, the SEO panel and the publish gate.
2. Keyword links (`Seo.Linking`) in the renderer and Site's default template.
3. Sitemaps, robots.txt and redirects served through Site; Site's own become the fallback.
4. IndexNow.
5. Export to the cloud Readers service.

## Open points

- The exact limits in the starter policy, per language (Arabic headlines run longer in characters).
- Whether checks run on the rendered page always, or only on save and publish (cost).
- Tag pages: Site has no tag or section pages yet, so keyword links use `sameAs` until it does.
- How Content's public post carries the linking settings and the concepts (one call or two).
