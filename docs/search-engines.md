# Telling search engines when a post changes

What the module does when Content publishes, updates, moves or takes down a post, and what it can honestly promise. Checked
against the engines' current documents on 2026-12-21.

## What Google still accepts

| Route | Status | Used here |
|---|---|---|
| Sitemap "ping" (`google.com/ping?sitemap=`) | **Retired** (announced June 2023; answers 404) | No |
| Up-to-date sitemap and Google News sitemap with a correct `lastmod`, listed in `robots.txt` | The supported way for news | Yes, always, with no setting |
| Search Console API, `sitemaps.submit` (`PUT /webmasters/v3/sites/{property}/sitemaps/{feedpath}`) | Supported; scope `webmasters`; the account must be an owner of the property | Yes, optional (service account key) |
| Indexing API (`urlNotifications:publish`) | **Only job posting and livestream (broadcast event) pages** | Optional, off by default, with a warning |
| IndexNow | Not Google; Bing, Yandex, Naver, Seznam and Yep share what one of them receives | Yes, optional |

## What the module does

1. **At once, always**: a publish, update, address change or takedown makes the sitemaps and the news sitemap be read from
   Content again (`SiteCacheEpochs`), so the next crawl sees the new `lastmod`.
2. **If the tenant switched it on** (`seo.notify`): the post's addresses (every language's, the canonical one and the old ones that
   now redirect; for a takedown, the addresses that are gone) join the waiting notification of each engine. The first change starts a
   wait (default 60 seconds, 0 to 3600); later ones join it, so a burst of edits is one call.
3. **A background job** (every 15 seconds, per tenant, under a database lock so replicas do not both send) sends what is due and
   writes the engine's answer on the row: 429, 5xx and network failures are tried again after 1, 5, 15 and 60 minutes (five tries);
   a refusal (403, 422 ...) is not retried and shows why.
4. **Search engines page** (`/seo/search-engines`, needs `seo.notify`): settings, the log with answers, "Send now" (all waiting,
   or one failed notification again) and "Submit the sitemaps now".

## What it promises, and what it does not

- It promises that the sitemaps are fresh the moment a post changes and that every enabled engine is told once per burst, with a log.
- It does **not** promise Google indexes a post at a certain time. Search Console tells Google the sitemaps changed; Google
  decides when to crawl. There is no supported way to force it for news pages.
- IndexNow engines usually crawl faster; Google does not take part in IndexNow.
- Only the **site address** is used to build absolute addresses (setting, else the publication profile's primary host). A site with
  a different host per language is told on the main host only.

## Secrets and settings

- Per tenant, table `seo.notify_settings` (one row) and `seo.notify_log` (queue and log).
- The Google service account key (JSON) and the IndexNow key are kept through the platform's `ISecretVault` (Data Protection by
  default, scoped by purpose, tenant and subject). The row holds only references. No endpoint, event or log line returns a key;
  the page shows the account's e-mail and "a key is saved".
- IndexNow's key is made by the module (32 hex characters) and served by Site as `/{key}.txt`, which is how the engines verify the site.
- `seo.notify` guards the settings, the log and send-now.
