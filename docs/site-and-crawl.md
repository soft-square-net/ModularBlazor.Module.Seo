# Site and crawling (design)

Status: **proposal**, part of the Module.Seo design ([design.md](design.md)). The site as search engines see it: its
pages beyond posts, its identity, its languages, what crawlers may do, feeds, environments and caching.

## Contents

1. [Languages and regions](#languages-and-regions)
2. [Site pages](#site-pages)
3. [The publication profile](#the-publication-profile)
4. [Robots and AI crawlers](#robots-and-ai-crawlers)
5. [Sitemaps](#sitemaps)
6. [Feeds](#feeds)
7. [Web Stories](#web-stories)
8. [AMP](#amp)
9. [Environments and leaks](#environments-and-leaks)
10. [Caching and CDN](#caching-and-cdn)

## Languages and regions

- **A subfolder for every language**: `/ar/news/…`, `/en/news/…`, on the primary host (or a host per language when
  the policy says so). Today's addresses (`/{prefix}/{slug}`, `?lang=`) answer **301** to the new ones; Content's
  address history keeps the old ones.
- **Regional editions** (for example Egypt and Gulf, both Arabic) are variants of the home and section pages, not
  copies of posts: a post exists once, with one canonical address.
- **No redirect by IP.** Googlebot crawls from the US and would never see other editions. With the GeoIP module, a
  dismissible banner suggests the reader's edition; the page itself doesn't change.
- **Datelines**: the dateline links a place (a Keywords Place concept or a Taxonomies term), written as
  `locationCreated` and `contentLocation` (`Place` with its coordinates).

## Site pages

Site renders them with **list displays** (displays design); Module.Seo gives their titles, descriptions, `noindex` and
sitemap entries.

| Page | Address | Shows | JSON-LD |
| --- | --- | --- | --- |
| Home | `/{language}/` | The edition's home | `WebSite`, `NewsMediaOrganization` |
| Section | `/{language}/{term-slug}` | The term's description, its posts | `CollectionPage`, `ItemList` |
| Tag | `/{language}/tags/{slug}` | The concept's description, its posts | `CollectionPage`, `ItemList`, `about` the concept (`sameAs`) |
| Author | `/{language}/authors/{slug}` | The profile, the author's posts | `ProfilePage` with a `Person` |

- **Pagination**: `?page=2`; each page is its own canonical, with " – page 2" in its title. No `rel=prev/next`.
- **Thin tags**: a tag with fewer than N posts (policy, default 3) is `noindex` and left out of sitemaps; its link
  still works.
- **Breadcrumbs**: Home › Section › Post on post pages, shown and written as `BreadcrumbList`.
- Keyword links point to tag pages once they exist (until then, to the concept's first `sameAs`).

## The publication profile

Part of the SEO policy, per language (permission `seo.policy`):

- name, alternate name, logo (at least 112 px; a 600×60 logo for AMP), `sameAs` (the publication's social profiles),
  the primary host;
- links to the **trust pages** the tenant writes: `publishingPrinciples`, `correctionsPolicy`, `ethicsPolicy`,
  `masthead`, `ownershipFundingInfo`, `actionableFeedbackPolicy`, `verificationFactCheckingPolicy`,
  `unnamedSourcesPolicy`;
- the X handle (`twitter:site`), the Google News publication name.

Written on every page as the `publisher` (`NewsMediaOrganization`), and on the home page with `WebSite` (name and
alternate name, which Google uses as the site name; no `SearchAction`, since the sitelinks search box is retired).

## Robots and AI crawlers

`robots.txt` is built from the policy, by **crawler group**, from a list of crawlers that ships and updates with
Module.Seo:

| Group | Examples | Default |
| --- | --- | --- |
| Search | Googlebot, Bingbot, … | Allowed |
| AI answers (link back to the source) | OAI-SearchBot, ChatGPT-User, PerplexityBot, … | **Allowed** |
| AI training | GPTBot, Google-Extended, ClaudeBot, CCBot, Applebot-Extended, Bytespider, … | **Blocked** |

- Overrides per crawler, paths to keep out, extra lines.
- **`/.well-known/tdmrep.json`** (the EU text-and-data-mining opt-out) follows the training choice.
- **`llms.txt`**: optional (off by default), made from the publication profile, the sections and recent important
  posts.

## Sitemaps

Served by Module.Seo through Site, on the primary host:

- `/sitemap.xml`: an index of parts by month (split above 50,000 addresses), with `lastmod`, `hreflang` alternates and
  `x-default`, `image:image` and, for video posts, `video:video`;
- `/sitemap-news.xml`: the last 48 hours (at most 1,000), with the publication name and the post's language;
- sections, tags (not thin ones), authors and post kinds with a list page (in the languages that have such a post) in
  their own part;
- Web Stories in their own part;
- published tournaments of Module.Tournament (the list page, each tournament and each match's page, in every language, with `hreflang`
  alternates) in `sitemap-tournaments.xml`, when the module is there (`Seo:Tournaments`);
- listings on the market of Module.RealEstate (the search page and each listing, in every language, with `hreflang`
  alternates and the listing's last change) in `sitemap-properties.xml`, when the module is there (`Seo:RealEstate`);
- left out: `noindex` posts, posts with a canonical elsewhere, left-out prefixes, untranslated languages.

## Feeds

RSS 2.0 and Atom for the home page, each section, tag and author (`/{language}/feed.xml`,
`/{language}/{term-slug}/feed.xml`, …), with the full lead image and summary, linked from each page with
`<link rel="alternate">`. Chrome's and Discover's **Follow** uses them, and so do news apps.

## Web Stories

- A starter post kind **`post.story`**: a sequence of full-screen pages, each an image or a video with short text and
  an optional link, plus a **3:4 poster** (a Storage crop).
- Edited in a **story mode of the ContentDesigner studio**: the pages as a strip, each page a small canvas, with the
  same toolbar overrides.
- Served at `/{language}/stories/{slug}` as AMP story pages **whatever the tenant's AMP setting** (stories are AMP by
  nature), validated with the AMP validator, with the JSON-LD and poster Google asks for, in their own sitemap part.

## AMP

AMP versions of posts are **optional per tenant, off for new tenants** (Google no longer needs AMP for Top Stories).
When off: `/amp/…` answers 301 to the post's page, `amphtml` isn't written, and the AMP view and display trees are
hidden in the editors. Existing tenants keep AMP until they turn it off.

## Environments and leaks

- **Only site hosts may be indexed.** The gateway adds `X-Robots-Tag: noindex, nofollow` to every answer on any other
  host (the newsroom app, API hosts, the identity host, dashboards), and their `robots.txt` is `Disallow: /`.
- **An "indexable" flag per environment**, off by default except in production. Off: Site marks every page `noindex`,
  serves a "Disallow all" robots.txt, sends no IndexNow pings and submits no sitemaps, and shows a "staging" ribbon.
- **Previews**: signed, expiring links (`/preview/{token}`), `noindex`, never cached, never in sitemaps or IndexNow.
- **If something leaks**: with Search Console connected, the health report lists addresses indexed on a non-site host,
  with a guide (410 or `noindex`, and Google's removal tool).

## Caching and CDN

- **Site today**: its own cache (up to 60 s, a publication check every 2 s), ETag and 304, nothing kept by browsers by
  default.
- **With a CDN**: `Cache-Control: public, s-maxage=…, stale-while-revalidate=…`, and **cache tags** per post,
  section, tag, author and display. A provider contract, **`ICdnPurger`** (Cloudflare, Fastly, Azure Front Door, or
  none), purges by tag on publish, correction, live update, takedown, display publish and policy changes.
- **Takedowns are a hard purge**, and a taken-down post is never served stale, even when the origin fails.
- **Times**: news sitemap 1 minute, other sitemaps 5 minutes, robots.txt 1 hour; renditions `immutable` (a version in
  the URL).
- No `Vary: User-Agent` (the language is in the path); correct `Last-Modified` and ETag keep crawling light.
