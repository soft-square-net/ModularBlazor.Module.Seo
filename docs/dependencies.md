# What other modules need (design)

Status: **proposal**, part of the Module.Seo design ([design.md](design.md)). The changes the SEO design asks of other
modules and of the platform. Each becomes its own design or PR in that module's repo; nothing here is agreed with
those modules yet.

| Module | Change | For |
| --- | --- | --- |
| **Platform** | `IPublishCheck` contract; Content asks every provider before publishing | The publish gate |
| | `IKeywordSuggester`, `ITrendSource`, `ICdnPurger` contracts | Suggestions, topic research, CDN purges |
| | An "indexable" flag per environment | Keeping staging out of search |
| **Gateway** | `X-Robots-Tag: noindex, nofollow` and `Disallow: /` on every non-site host | Leaks |
| **Content** | `content.publish-override` (the gate's override, recorded) | The publish gate |
| | Permissions per field group, for `content.edit-seo` | SEO editors on published posts |
| | Language subfolders in addresses (`/{language}/{prefix}/{slug}`), old ones answering 301 | Languages |
| | Suggested slugs without stop words; Arabic or transliterated slugs by policy | URLs |
| | `dateModified` only on substantive changes (headline, body share, correction, live update) | Freshness |
| | Signed, expiring preview links | Leaks |
| | A stored `legacyUrl` / legacy id on imported posts | Migration |
| | The `seo` values below on the starter posts | Everything |
| **DynamicFields** | Starter `seo` values: `seoTitle`, `ogTitle`, `ogDescription`, `ogImage`, `xTitle`, `xDescription`, `xImage`, `noindex`, `canonical`, `keywordLinks`, `keywordLinkExceptions`, `cornerstone`, `relatedPinned`, `relatedHidden` | Page rules, linking |
| | New starter kinds: `post.live`, `post.story`, `post.recipe`, `post.event`, `post.fact-check`; blocks `block.update`, `block.correction`, `block.sources` | News, live, stories, rich results, trust |
| | JSON-LD: typed concepts, image credit and license, video key moments, `LiveBlogPosting`, `ClaimReview`, `Recipe`, `Event`, `workTranslation`, `Place`, `citation` | Markup |
| | Displays: `seo.related` and `paywall` nodes; ratio crops and `srcset` in the renderer; AMP trees optional | Displays design |
| **Storage** | **Renditions on demand**: sizes, WebP/AVIF, crops (16:9, 4:3, 1:1, 1.91:1, 3:4) around a **focal point** set in its image editor; `immutable` versioned URLs; readable file names | Images |
| | Video metadata: duration, size, a poster frame; WebVTT caption files | Video |
| **Organization** | Public author profiles on members, and **guest authors** without accounts | Authors |
| **Site** | Language subfolders; home, section, tag and author pages with list displays; pagination; breadcrumbs | Site pages |
| | Forwarding SEO paths to Module.Seo; manual redirects and the primary host from its cache | Sitemaps, redirects, hosts |
| | Feeds (RSS, Atom); Web Story pages; AMP optional | Feeds, stories |
| | 404 counts; render time and page weight per post | Health |
| | Cache tags and `ICdnPurger` purges; hard purge on takedown | CDN |
| | No redirect by IP; an edition banner with the GeoIP module | Regions |
| **ContentDesigner** | Story mode in the studio; the AMP view hidden when AMP is off | Stories, AMP |
| **NewsRoom** | SEO and refresh tasks on the board; the Trends panel with "Create assignment" | Workflow, topic research |
| **Module.Ai** | An `IKeywordSuggester` provider; an `IPublishCheck` provider for readability; angles for trends; title rewrites from queries | Suggestions, checks, research |
| **Keywords** | Create concept from a suggested name, with type and `sameAs` candidates | Suggestions |
| **Readers** | Exporting sitemap entries, robots.txt and redirects to the cloud Readers service | Cloud sites |
