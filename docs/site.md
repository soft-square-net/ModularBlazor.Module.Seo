# The site's settings and public answers (as built)

Wave 9c of [the rollout](rollout.md) (phase 3, "the site"). The design is in [site-and-crawl.md](site-and-crawl.md);
this page says what was built, and the shapes Site (wave 10c) and Content (wave 10a) build on.

## Contents

- [In the policy](#in-the-policy)
- [Crawlers](#crawlers)
- [Manual redirects](#manual-redirects)
- [Public answers](#public-answers)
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
| | `site.llmsTxt` | off | Whether `/llms.txt` is served (its content comes in 10b) |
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
most 500 characters, no control characters), the threshold 0 to 1000, the primary host a host name.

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
blocked crawlers last; the `Sitemap:` lines (from 10b); the extra lines.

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

### `GET /api/seo/site/{**path}`: the crawl files

| Path | Type | Kept |
| --- | --- | --- |
| `robots.txt` | `text/plain; charset=utf-8` | 1 hour |
| `.well-known/tdmrep.json` | `application/json` | 1 hour |

Any other path is 404. Site forwards `/robots.txt` and `/.well-known/tdmrep.json` to these (and keeps its plain ones for
tenants without Module.Seo).

**Room for 10b**: each file is an `ISiteFile` (UseCases/Site) registered in the module's services: `Serves(path)`,
`ServeAsync(SiteRequest)` (the path, the current policy, the indexable flag and the tenant; null answers 404), and
`SitemapPath`: a file that names one is listed in `robots.txt` as `Sitemap: https://{primaryHost}/{path}`. The sitemaps
(`sitemap.xml`, `sitemap-news.xml`, the parts), the feeds (`{language}/feed.xml`, …) and `llms.txt` (only while
`site.llmsTxt` is on) plug in there without touching the route. Thin tags: `ILinkGraphStore.PostsNamingCountAsync`.

## Screens

The SEO menu gains two pages, for holders of `seo.policy` (others read them):

- **Site and crawlers** (`/seo/site`): each crawler group allowed or blocked, with its crawlers and an access choice per
  crawler (as the group, allowed, blocked); other crawlers to block; paths kept out and extra `robots.txt` lines; the
  tag pages' path, the thin-tag threshold and `llms.txt`. Saving writes a policy version with the rules and profile as
  they are. The tag pages' path moved here from the policy page's keyword links.
- **Redirects** (`/seo/redirects`): search, a page of redirects, add, change and remove.
- **Publication profile** (`/seo/profile`): a "The site" card with the primary host and AMP; per language the home
  page's description and "Host in this language (optional)".

Arabic texts in `src/Module.Seo/i18n/ar.json`.

## For the next waves

- **10a (Content)**: read `amp` from `settings.json` (or `GET /policy/resolve`'s document) instead of
  `Content:Render:AmpTenants`; without Module.Seo, keep today's setting.
- **10b (Module.Seo)**: sitemaps, feeds and `llms.txt` as `ISiteFile`s; thin tags from `PostsNamingCountAsync` and
  `site.thinTagThreshold`; hosts from `SiteRequest.PrimaryHost` and the profile.
- **10c (Site)**: forward `/robots.txt`, `/.well-known/tdmrep.json` (and 10b's paths) to `/api/seo/site/…`; apply
  `redirects.json` and `hosts`; ask `head.json` for the home, section and tag pages; AMP off → `/amp/…` 301; indexable
  off → `noindex` everywhere and the staging ribbon.
- **10d, 10e**: hide the AMP trees and view when `settings.json`'s `amp` is false.
