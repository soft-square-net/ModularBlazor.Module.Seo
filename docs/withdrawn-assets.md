# Withdrawn files (MD3)

[العربية](withdrawn-assets.ar.md)

When Storage withdraws a file, Content replaces it in the live posts with a placeholder and raises
`content.post-updated.v1` with change `asset-withdrawn`. Module.Seo then:

| What | How |
|---|---|
| Post index and link graph | Reads the corrected post again, as for any update. |
| Sitemaps (with their image entries), news sitemap, feeds, `llms.txt` | Drops the tenant's cached lists, so the next request is made from Content's lists, which no longer name the file. |
| CDN | Hard purge of the tag `post-{postId}` through the platform's `ICdnCache`. |

## CDN

The seam is the platform's: a runtime module implements `ICdnPurger` and is loaded in the pool that runs Module.Seo.
Without one (the default) nothing is purged. A purge that fails makes the event be delivered again.

## IndexNow

Module.Seo does not ping IndexNow yet (it is design only, see [design](design.md#indexnow)), so nothing is pinged.

## Limits

- The cache is per replica. Other replicas answer the old sitemaps and feeds until their copy expires (five minutes at
  most; one for the news sitemap). The withdrawn address answers `410 Gone` meanwhile.
- Module.Site keeps its own copy and renews it on the same event; if it asks before Module.Seo handled the event, it can
  keep the old file for the file's `max-age`.
- Only the post's tag is purged. Nothing sends cache tags yet (neither Module.Site nor Storage), so a CDN set up today
  must also be purged of the file's own addresses by hand.
- Crawlers and browsers that already have the file keep it.
