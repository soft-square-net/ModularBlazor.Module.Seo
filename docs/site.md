# The site's settings and public answers (as built)

Waves 9c and 10b of [the rollout](rollout.md) (phase 3, "the site"). The design is in [site-and-crawl.md](site-and-crawl.md);
this page says what was built, and the shapes Site (wave 10c) and Content (wave 10a) build on.

## Contents

- [In the policy](#in-the-policy)
- [Crawlers](#crawlers)
- [Manual redirects](#manual-redirects)
- [Public answers](#public-answers)
- [Sitemaps, feeds and llms.txt](#sitemaps-feeds-and-llmstxt)
- [Screens](#screens)
- [For the next waves](#for-the-next-waves)

## In the policy

Two new sections of the policy document ([policy.md](policy.md)), versioned with the rules:

| Section | JSON | Starter | What |
| --- | --- | --- | --- |
| Site settings (`SiteSettings`) | `site.groups` | every group at its default | Allowed (`true`) or blocked per crawler group: `search`, `ai-answers` allowed, `ai-training` blocked |
| | `site.crawlers` | none | Overrides by user-agent token (`GPTBot: true`); a token the shipped list doesn't know is the tenant's own crawler |
| | `site.disallow` | none | Paths every crawler is kept out of (`/search`) |
| | `site.robotsLines` | none | Lines added at the end of `robots.txt` as they are |
| | `site.thinTagThreshold` | 3 | A tag page with fewer posts is `noindex` and out of the sitemaps; 0: never thin |
| | `site.llmsTxt` | off | Whether `/llms.txt` is served (see [below](#llmstxt)) |
| | `site.sitemapLeaveOut` | none | Address prefixes left out of the sitemaps (10b): `/opinion` leaves out `/ar/opinion/…` and `/en/opinion/…` |
| | `site.newsSitemapLeaveOutKinds` | none | Post kinds (`post.recipe`) left out of `sitemap-news.xml` only; they stay in the other sitemaps and indexable |
| Publication (`PublicationSettings`) | `publication.amp` | off | AMP pages for posts; off for new tenants |
| | `publication.primaryHost` | none | The host canonical addresses use; other site hosts answer 301 to it |

Also:

- **The tag pages' path** stays in the keyword link settings (`linking.tagPrefix`), so `Seo.Linking` and Site read one
  value. The starter policy now has `/tags`: a keyword links to `/tags/{slug}` and the site adds the language
  (`/ar/tags/{slug}`). It is edited on the Site page.
- **A host per language**: the profile's `primaryHost` in a language (now labelled "Host in this language") wins for
  that language. The site host of a language is: its own host, else the publication's primary host, else another
  language's, else the tenant's first host name (`ResolvePolicyHandler.SiteHost`; the SEO panel's search preview uses
  it too).
- **The home page's description** per language: `profiles.{lang}.description` (at most 500 characters).

A save without `site` keeps the current version's, and so does one without `publication` (the profile page sends only
`publication`, the policy page neither, the site page `site` and `linking`). A version saved before them reads with the
starter settings (`EffectiveSite`, `EffectivePublication`; `GET /policy` says `siteIsNew`). On the module's next
activation, a policy without `site` gets the starter site settings, no AMP, and `/tags` when it has no tag pages' path,
once, as its next version saved by `seo:starter` with the comment "The site settings" (`SitePolicyUpgrader`, after
`LinkingPolicyUpgrader`). A tag prefix the tenant chose is kept.

Validation: group keys from the list, user-agent tokens (`[A-Za-z0-9][A-Za-z0-9._-]{0,63}`, written as the shipped list
spells them), at most 200 overrides, 100 paths (each with a leading `/`, no spaces, `#` or `\`), 100 extra lines (at
most 500 characters, no control characters), the threshold 0 to 1000, the primary host a host name; at most 100 sitemap
prefixes, each a path that is not the root, with no `//`, spaces, `?`, `#`, `*` or `$` (stored with a leading `/` and no
trailing one).

## Crawlers

`CrawlerCatalog` (Core) ships the crawlers by group and is updated with the module, so a tenant's choice per group covers
crawlers added later:

| Group | Crawlers |
| --- | --- |
| Search | Googlebot, Bingbot, Applebot, DuckDuckBot, YandexBot, Baiduspider, Slurp, Qwantbot |
| AI answers | OAI-SearchBot, ChatGPT-User, PerplexityBot, Perplexity-User, Claude-SearchBot, Claude-User, DuckAssistBot, MistralAI-User |
| AI training | GPTBot, Google-Extended, ClaudeBot, anthropic-ai, CCBot, Applebot-Extended, Bytespider, Meta-ExternalAgent, cohere-training-data-crawler, Diffbot, Timpibot, omgili |

`robots.txt` (`RobotsTxt`): `User-agent: *` with the paths kept out (or `Allow: /`); then one group per crawler group
naming every blocked crawler with `Disallow: /` (an allowed crawler needs no lines: it follows `*`), the tenant's own
blocked crawlers last; the `Sitemap:` lines (`sitemap.xml`, `sitemap-news.xml`); the extra lines.

`/.well-known/tdmrep.json` (`TdmRep`, the W3C TDM Reservation Protocol): `[{"location":"/","tdm-reservation":1}]` while
AI training is blocked, `0` when it is allowed.

**The indexable flag** (`IEnvironmentIndexing`, the host's): off, `robots.txt` is `Disallow: /` for every crawler and
nothing else, `tdmrep.json` reserves, every head answer is `noindex` (reason `environment`) and `settings.json` says
`indexable: false`. A host without the flag counts as not indexable.

## Manual redirects

`Redirect` (Core/Site), table `seo.redirects` (migration `Redirects`, four engines): one per old address and tenant.

- **From**: a path on the site, decoded (`/أخبار`), without a trailing `/`, with its query when it has one
  (`/article.php?id=5`). A full address on the site keeps its path and query. Not the root (`/`), which goes to the
  default language's home; `/?p=12` is allowed.
- **To**: a path on the site (written like a From, the root stays `/`) or an http(s) address; none for 410.
- **Status**: 301, 302 or 410. Plus a note, who changed it and when.
- **No chains**: a redirect may not go to an old address that redirects (or is gone), and an old address may not be one
  another redirect goes to; the message says which redirect to change. A redirect can't go to itself.
- At most `Seo:MaxRedirects` (20 000) per tenant.

API, under `/api/seo/redirects`:

| Method and route | Permission | What it does |
| --- | --- | --- |
| `GET /?search=&page=&pageSize=` | any member | A page of redirects by old address (`search` in either address) |
| `POST /` `{ from, to, status, note }` | `seo.policy` | Adds one; 409 when the old address already redirects; 400 with the problem |
| `PUT /{id}` `{ from, to, status, note }` | `seo.policy` | Changes one, its old address included |
| `DELETE /{id}` | `seo.policy` | Removes one |

Content's address history answers posts' own old addresses (and `?lang=`); these are for everything else.

## Public answers

Under `/api/seo/site/`, **anonymous**, the tenant from the host name (`X-Forwarded-Host`) or `X-Tenant`. The JSON
answers are kept a minute (`Cache-Control: public, max-age=60`); Site keeps them in its cache and reads them again when
`settings.json`'s `version` changes.

### `GET /api/seo/site/settings.json`

```json
{
  "version": 7,
  "indexable": true,
  "amp": false,
  "primaryHost": "www.example.com",
  "hosts": { "ar": "www.example.com", "en": "en.example.com" },
  "languages": ["ar", "en"],
  "tagPrefix": "/tags",
  "thinTagThreshold": 3,
  "llmsTxt": false
}
```

- `version`: the policy version (0: the tenant never saved one).
- `primaryHost`: the publication's, else a language's, else the tenant's first host name; null when none is known.
- `hosts`: each profile language's host (its own, else `primaryHost`). Site answers 301 to it from any other site host.
- `languages`: the profile's languages. The default language is Site's (the tenant's), never chosen by IP.
- `tagPrefix`: where tag pages are (`/{language}{tagPrefix}/{slug}`); null: no tag pages.

### `GET /api/seo/site/redirects.json`

```json
{ "items": [ { "from": "/old-section", "to": "/ar/news", "status": 301 }, { "from": "/gone", "to": null, "status": 410 } ] }
```

By old address. Site compares the request's decoded path (no trailing `/`) with `from`; a `from` with a query matches
only that query. `to` is a path on the site or an http(s) address.

### `GET /api/seo/site/head.json?page=&language=&name=&description=&concept=&pageNumber=`

- `page`: `home`, `section` or `tag`; `language`: the page's language; `pageNumber`: 1 for the first.
- `name`, `description`: the section's or tag's name and description in the language, as Content's lists give them
  (wave 9a). Required `name` for a section or tag.
- `concept`: the tag's concept id, so Module.Seo counts its posts in that language (from its link graph) for thin tags.

```json
{ "page": "tag", "language": "ar", "pageNumber": 2, "title": "المترو – صفحة 2 – اليومية", "description": "…",
  "noindex": true, "noindexReason": "thin" }
```

- **Title**: the name, then `– page N` after the first page (`صفحة` in Arabic), then the publication's name in the
  language (the host when there is none). The home page's title is the publication's name.
- **Description**: the section's or tag's own; the home page's is the profile's `description`.
- **noindex**: `environment` (the indexable flag is off) or `thin` (a tag with fewer posts than the threshold); links
  are still followed. 400 for an unknown page, a missing language or name, or a page number under 1.

### `GET /api/seo/site/profile.json?language=`

The publication in a language, for the `publisher` of Site's JSON-LD (the article's and the home page's): the profile in
that language, else in its primary language (`ar` for `ar-eg`). Anonymous, kept a minute.

```json
{ "language": "ar", "name": "اليومية", "alternateName": "Daily",
  "logo": { "url": "https://cdn.daily.com/logo.png", "width": 512, "height": 512 },
  "sameAs": ["https://www.wikidata.org/wiki/Q1"] }
```

Every part but `language` is left out when the profile has none (a language with no profile answers `language` alone). `logo`
is the profile's logo as picked (its public address and size); AMP's own 600×60 logo is not part of this answer. 400 for a
language that is not one.

### `GET /api/seo/site/{**path}`: the crawl files

| Path | Type | Kept |
| --- | --- | --- |
| `robots.txt` | `text/plain; charset=utf-8` | 1 hour |
| `.well-known/tdmrep.json` | `application/json` | 1 hour |
| `sitemap.xml`, `sitemap-pages.xml`, `sitemap-posts-{yyyy}-{MM}.xml`, `sitemap-tournaments.xml`, `sitemap-properties.xml` (and `…-2.xml`) | `application/xml; charset=utf-8` | 5 minutes |
| `sitemap-news.xml` | `application/xml; charset=utf-8` | 1 minute |
| `{language}/feed.xml`, `{language}/{term-slug}/feed.xml`, `{language}{tagPrefix}/{slug}/feed.xml` | `application/rss+xml; charset=utf-8` | 5 minutes |
| the same with `atom.xml` | `application/atom+xml; charset=utf-8` | 5 minutes |
| `llms.txt` | `text/plain; charset=utf-8` | 1 hour |

Any other path is 404, and so is a sitemap, feed or `llms.txt` there is none of (below). When Content's lists cannot be
read, the sitemaps, feeds and `llms.txt` answer 503 (Site keeps what it has). Site forwards these paths (and keeps its
plain sitemap and `robots.txt` for tenants without Module.Seo).

**The files**: each is an `ISiteFile` (UseCases/Site) registered in the module's services: `Serves(path)`,
`ServeAsync(SiteRequest)` (the path, the current policy, the indexable flag and the tenant; null answers 404), and
`SitemapPath`: a file that names one is listed in `robots.txt` as `Sitemap: https://{primaryHost}/{path}`. Wave 10b's
files are more `ISiteFile`s; `robots.txt` names `sitemap.xml` and `sitemap-news.xml`.

## Sitemaps, feeds and llms.txt

Wave 10b. Every file is made from **Content's public lists** (wave 9a: `GET /api/content/public/lists/{language}`,
`…/terms/{termIdOrSlug}`, `…/concepts/{conceptIdOrSlug}`), read anonymously through the gateway with the request's tenant
(`ContentSiteLists`), and kept per tenant by `SiteCatalog` (the sitemaps' reads five minutes, the news sitemap's one), so a
crawler reading the index and then its parts costs one pass over the lists.

**Tournaments.** `sitemap-tournaments.xml` lists the list page `/{language}/{prefix}` and each published tournament's page `/{language}/{prefix}/{id}` of Module.Tournament, read anonymously from `GET /api/tournament/public/tournaments` (`TournamentSiteList`, 100 at a time, kept five minutes). Each match with two teams known (not a bye) also gets its page `/{language}/{prefix}/{id}/matches/{number}`, read from `GET /api/tournament/public/matches` (100 tournaments at a time, kept five minutes; a Tournament without it adds none). Settings: `Seo:Tournaments:Enabled` (true), `PathPrefix` (`tournaments`, the same as `Site:Tournaments:Prefix`; set both), `MaxTournaments` (5000), `IncludeMatches` (true), `MaxMatches` (20000), `IncludeTeams` (true) and `MaxTeams` (20000). Each team of a tournament also gets its page `/{language}/{prefix}/{id}/teams/{teamId}`, from the `teams` ids of the same `GET /api/tournament/public/matches` list (a Tournament that does not give them adds none). Each address has its other languages and `x-default` (the first language) as alternates and no `lastmod` (the public list gives none, and the page changes with every result). A tenant without the module (404) or with no published tournament gets no part; a prefix left out of sitemaps by the policy is left out here too; when the module cannot be asked the sitemaps answer 503.

**Property listings.** `sitemap-properties.xml` lists the search page `/{language}/{prefix}` and each listing on the market `/{language}/{prefix}/{id}` of Module.RealEstate, read anonymously from `GET /api/realestate/public/listings` (`RealEstateSiteList`, 100 at a time, kept five minutes). Settings: `Seo:RealEstate:Enabled` (true), `PathPrefix` (`properties`, the same as `Prefix` in `Site:ModulePages:realestate`; set both) and `MaxListings` (5000). Each address has its other languages and `x-default` (the first language) as alternates; a listing has `lastmod` (its last change), the search page has none. A tenant without the module (404) or with no listing on the market gets no part; a prefix left out of sitemaps by the policy is left out here too; when the module cannot be asked the sitemaps answer 503.

- **Languages**: the publication profile's (`settings.json`'s `languages`); a tenant whose profile has none gets
  `Seo:SiteLanguages` (`en`, `ar`). **Hosts**: each language's (`hosts`), every address absolute and escaped
  (`/ar/أخبار` → `/ar/%D8%A3…`). A host is a name without a port, so addresses are `https://{host}/…`; for a site on another
  scheme or port set `Seo:PublicBaseUrl` (`http://{tenant}.localhost:5280`, as `Site:PublicBaseUrl` of Module.Site): its
  scheme and port are used for that host in the sitemaps, the feeds, `llms.txt` and `robots.txt`.
- **The indexable flag off**: the sitemaps and `llms.txt` are **404** (not empty): there is nothing to crawl, and
  `robots.txt` (`Disallow: /`) names none. Feeds are still served: they are for readers, and the pages they link to carry
  `noindex`. 404 too when no host is known.

### Sitemaps

| File | What |
| --- | --- |
| `sitemap.xml` | The index (on the primary host) of the parts below, each with its newest `lastmod` |
| `sitemap-pages.xml` | Each language's home page (`/{language}/`), section pages (`/{language}/{term-slug}`) and tag pages (`/{language}{tagPrefix}/{slug}`) that have posts |
| `sitemap-posts-{yyyy}-{MM}.xml` | The posts that first went live that month (UTC), newest month first |
| `sitemap-news.xml` | Google News: the posts that first went live in the last 48 hours, at most 1,000 |

- **Split above 50,000 addresses**: a month (or the pages) with more goes on in `…-2.xml`, `…-3.xml`. An address is one
  language version (a post in two languages is two addresses).
- **Each address**: `lastmod` (`updatedAt`: when what readers get last changed), `xhtml:link` alternates for its other
  language versions that are listed themselves, then `x-default` (the post's own language: Content gives its addresses
  that one first; the root `/` for home pages; the first site language for a section or tag), and the lead image
  (`image:image`). News entries have the publication's name (the profile's Google News name, else its name, in the
  post's language) and the language as Google News writes it (`ar` for `ar-eg`; `zh-cn`, `zh-tw`).
- **Left out**: `noindex` posts, posts whose canonical address is elsewhere (`canonicalElsewhere`), addresses under a
  path kept out of `robots.txt` (as crawlers match it) or a sitemap prefix left out (`site.sitemapLeaveOut`, after the
  language or as written), and languages a post is not in (Content lists a post only in its own language and its
  translations').
- **Sections**: Content has no list of sections yet, so they come from the link graph: its posts' primary categories
  (`ILinkGraphStore.SectionsAsync`), whose Taxonomies term is read from Content's category ids (`{pressId}-{termId}`; a
  category made before terms is tried as a term slug), each confirmed with its list (`…/terms/{id}?pageSize=1`), which
  gives the slug, the name and the newest post. At most `Seo:SitemapMaxSections` (200).
- **Tags**: the concepts posts name (`ILinkGraphStore.NamedConceptsAsync`, the most named first, at most
  `Seo:SitemapMaxTags`, 1000), less the **thin** ones, counted as `head.json` counts them (`PostsNamingCountAsync` in the
  language, under `site.thinTagThreshold`), each confirmed with its list. None while the site has no tag pages
  (`linking.tagPrefix` empty).
- **Posts**: every page of each language's list, 100 at a time, at most `Seo:SitemapMaxPosts` (100,000) per language.

### Feeds

RSS 2.0 (`feed.xml`) and Atom (`atom.xml`) per language for the home page (`/{language}/feed.xml`), each section
(`/{language}/{term-slug}/feed.xml`, a term's slug or id) and each tag (`/{language}/tags/{slug}/feed.xml` with the
policy's tag prefix): the first page of the list, `Seo:FeedItems` (30) posts, newest first. The title is the section's or
tag's name with the publication's (`Metro – Daily`), or the publication's; the description the term's, concept's or
profile's. Each item: title, address (also its `guid` / `id`), first publication date, `updated` (Atom), the summary, and
the **full lead image** as Media RSS `media:content` (address, type, width, height, alternative text), in Atom also a
`link rel="enclosure"`. The feed's author is the publication (authors come in phase 5). 404 for a language that is not
the site's, a section or tag there is not, or another path ending in `feed.xml`.

### llms.txt

Only while `site.llmsTxt` is on (and the environment may be indexed), in llmstxt.org's format: the publication's name
(`#`, in the language served on the primary host), its description (`>`), its alternate name; with several languages,
each one's home page; then per language its **sections** (name, address, description) and its **important posts**: the
cornerstones (operations.md), newest first, those the sitemaps list, at most 20; then under `## Optional` the sitemap
and each language's RSS feed.

## Screens

The SEO menu gains two pages, for holders of `seo.policy` (others read them):

- **Site and crawlers** (`/seo/site`): each crawler group allowed or blocked, with its crawlers and an access choice per
  crawler (as the group, allowed, blocked); other crawlers to block; paths kept out and extra `robots.txt` lines; the
  prefixes left out of the sitemaps (10b); the tag pages' path, the thin-tag threshold and `llms.txt`. Saving writes a policy version with the rules and profile as
  they are. The tag pages' path moved here from the policy page's keyword links.
- **Redirects** (`/seo/redirects`): search, a page of redirects, add, change and remove.
- **Publication profile** (`/seo/profile`): a "The site" card with the primary host and AMP; per language the home
  page's description and "Host in this language (optional)".

Arabic texts in `src/Module.Seo/i18n/ar.json`.

## For the next waves

- **10a (Content)**: read `amp` from `settings.json` (or `GET /policy/resolve`'s document) instead of
  `Content:Render:AmpTenants`; without Module.Seo, keep today's setting.
- **10b (Module.Seo)**: built ([above](#sitemaps-feeds-and-llmstxt)).
- **10c (Site)**: forward `/robots.txt`, `/.well-known/tdmrep.json`, `/sitemap.xml`, `/sitemap-*.xml`, `/llms.txt`
  (only when `settings.json`'s `llmsTxt`), `/{language}/feed.xml`, `/{language}/atom.xml` and the same under a section
  or tag page (`/{language}/{term-slug}/feed.xml`, `/{language}{tagPrefix}/{slug}/feed.xml`) to `/api/seo/site/…`,
  passing on the status (404, 503), `Content-Type` and `Cache-Control`; link the feeds from the pages; apply
  `redirects.json` and `hosts`; ask `head.json` for the home, section and tag pages; AMP off → `/amp/…` 301; indexable
  off → `noindex` everywhere and the staging ribbon.
- **10d, 10e**: hide the AMP trees and view when `settings.json`'s `amp` is false.
