# Page rules (design)

Status: **proposal**, part of the Module.Seo design ([design.md](design.md)). What a post's page must carry, how it is
checked, and the markup it produces. Every rule here is a check in the policy (off, warning, blocks) unless it says it
is applied by the renderer.

## Contents

1. [Images](#images)
2. [Title](#title)
3. [Description and social cards](#description-and-social-cards)
4. [Body](#body)
5. [URL and slug](#url-and-slug)
6. [Translations](#translations)
7. [Authors and trust](#authors-and-trust)
8. [News, live and corrections](#news-live-and-corrections)
9. [Video](#video)
10. [Rich results](#rich-results)
11. [Paywall (hook)](#paywall-hook)
12. [Starter policy](#starter-policy)

## Images

**Renditions come from Storage, on demand** (see [dependencies.md](dependencies.md)): one URL per rendition,
`/api/storage/public/{id}/{w}x{h}.{webp|avif|jpg}?fp=…&v=…`, made on first request and cached, served `immutable`
(the `v` changes when the file or its focal point does).

| Concept | Rule or behaviour |
| --- | --- |
| **Focal point** | Set once per image in Storage's image editor. Every crop is cut around it |
| **Crops** | 16:9, 4:3 and 1:1 (Article rich results), 1.91:1 at 1200×630 (social cards), 3:4 (Web Story posters) |
| **Responsive** | The renderer writes `srcset` (320, 640, 960, 1280, 1920 px; WebP and AVIF with a JPEG fallback) and always `width` and `height` |
| **Lead image** | Loaded eagerly with `fetchpriority="high"`; every other image is lazy. JSON-LD `image` lists the three ratio crops |
| **Lead image size** | Warning under 1200 px wide; **blocks** under 696 px (Google's minimum) |
| **Alternative text** | Required (blocks). Warnings: it is the file name, longer than 125 characters, starts with "image of" / "صورة", or repeats the caption word for word |
| **File name** | Served at a readable name from the caption or headline (`/…/cairo-metro-line-4.webp`), not an id |
| **Credit and license** | `ImageObject` gets `creditText`, `creator`, `copyrightNotice`, `license` and `acquireLicensePage` when the image has them |
| **Large previews** | `<meta name="robots" content="max-image-preview:large">` on post pages (Discover) |
| **Image sitemap** | `image:image` for the lead image and the body's images (see [site-and-crawl.md](site-and-crawl.md)) |

## Title

| Concept | Rule or behaviour |
| --- | --- |
| **Headline and SEO title** | `headline` is the page's `<h1>` (renderer). The optional `seoTitle` becomes `<title>`; JSON-LD `headline` stays the real headline |
| **Template** | `<title>` = `{seoTitle or headline} – {site name}` by default; the template is per language in the policy. The site name does not count toward the length |
| **Length in pixels** | Measured at Google's result font (about 580 px), fair for Arabic and English alike; warning above. The panel shows a preview of the search result. Google News: headline under 110 characters |
| **Unique** | Warning when another published post has the same title, or the same description |
| **Subject up front** | Warning when the post's `about` concept isn't in the first half of the title |
| **Style** | Warning on ALL CAPS, more than one "!" or "?", or a title that differs from the headline only by clickbait words |

## Description and social cards

- **`description`** is the meta description. Required (blocks). Measured in pixels (about 920 px). When empty, the
  panel offers the summary as a start; it never fills it in silently.
- **Two optional social sets**, each with a title, a description and an image, falling back to the SEO values:
  - **Open Graph** (Facebook, LinkedIn, WhatsApp, Telegram, which all read `og:*`): `ogTitle`, `ogDescription`,
    `ogImage`;
  - **X**: `xTitle`, `xDescription`, `xImage`.
- Written by the renderer: `og:type=article`, `og:title`, `og:description`, `og:image` (the 1.91:1 crop, with its
  size), `og:locale` and `og:locale:alternate`, `article:published_time`, `article:modified_time`, `article:section`,
  `article:tag`; `twitter:card=summary_large_image`, `twitter:site` from the publication profile.

## Body

| Concept | Rule or behaviour |
| --- | --- |
| **Word count** | A minimum **per post kind** (thin content), a warning by default. Starter: news 150, article 300, review 400, photo story, video and story 0. Counted per language; Arabic words are split on spaces only, so clitics (و، ال، ب) aren't counted apart |
| **Reading time** | Shown in the panel; optionally on the page and as `timeRequired` |
| **Structure** | Warning when more than 300 words pass without a subheading (a section or a heading), or a paragraph runs over 150 words. Heading levels come from the outline (displays design) |
| **First paragraph** | Warning when the `about` concept isn't in it |
| **Links** | At least one internal link (warning); more than about one external link per 100 words (warning); empty or "here" link text (warning). Keyword links and manual links share the policy's limit, manual first |
| **Strong match left out** | See keyword suggestions in [design.md](design.md) |
| **Freshness** | `dateModified` changes only on a substantive change: the headline, the body text by more than the policy's share (default 10%), a correction, a live update. A typo fix doesn't change it |

## URL and slug

- Addresses are **`/{language}/{prefix}/{slug}`**: a subfolder for every language (see
  [site-and-crawl.md](site-and-crawl.md)), the post kind's prefix, the post's slug in that language. No dates or ids.
- **Suggested slug**: made from the headline on first save, without stop words (English: *a, the, of, …*; Arabic:
  *في، من، على، عن، إلى، …*). Warning above **75 characters**; 200 stays the hard limit (Content).
- **Script**: Arabic posts get **Arabic slugs** by default; the policy can switch a tenant to **transliterated Latin**
  slugs.
- **Changing a published slug** is allowed: Content keeps the old address and answers 301 (as today); the panel
  warns "this changes the address; old links will redirect".

## Translations

- A language the post **isn't translated into has no address**. `hreflang` (with `x-default` = the post's original
  language) and sitemaps list only published translations. The site never shows the original under another language's
  address.
- Each translation has its own slug, title, description and social sets; the check warns when they are missing.
- JSON-LD: `inLanguage`, and `workTranslation` / `translationOfWork` between the language versions.

## Authors and trust

Author profiles live in the **Organization module** (see [dependencies.md](dependencies.md)): a public profile per
member, and **guest authors** without accounts.

- **Profile**: public name, photo, bio per language, job title, expertise (Keywords concepts), `sameAs` (X, LinkedIn,
  Wikipedia), an optional public email. Site serves author pages from it.
- **JSON-LD**: `author` is a `Person` with `url` (the author page), `jobTitle`, `knowsAbout`, `sameAs`; `editor`;
  `reviewedBy` for posts that need expert review (health, finance); `citation` from a new `block.sources` list.
- **Fact checks**: a `post.fact-check` kind (the claim, who made it, the rating) written as `ClaimReview`. Google no
  longer shows fact-check snippets in Search, but its Fact Check Explorer and other tools read them.
- **Checks**: a post without a staff or guest author (warning; the policy may allow "Staff"); authors without a bio or
  photo appear on a report.
- **Publication trust pages** (ethics, corrections, masthead, …) are in the publication profile
  ([site-and-crawl.md](site-and-crawl.md)).

## News, live and corrections

- **Google News**: the news sitemap, accurate `datePublished` / `dateModified`, bylines with author pages, the
  publication name from the profile.
- **Live coverage**: a starter post kind **`post.live`** (`LiveBlogPosting`): its body holds timestamped
  **`block.update`** items (time, headline, text, media), published one by one; `coverageStartTime` /
  `coverageEndTime`; JSON-LD `liveBlogUpdate`. Each update changes `dateModified`, purges the page's cache and pings
  IndexNow (throttled).
- **Corrections**: a **`block.correction`** (date and text) for every post kind, shown on the page and written as
  `correction` (`CorrectionComment`). It counts as a substantive change.
- **Embargo**: Content's scheduling holds the post; Module.Seo makes sure nothing leaks before it is live: no sitemap
  entry, IndexNow ping, link-graph or suggestion index entry.
- **Core Web Vitals**: the lead image first, sizes always set, no layout shift from late blocks (renderer); field data
  in the reports ([operations.md](operations.md)).

## Video

- **`VideoObject`** for `post.video` and for videos inside other posts: `thumbnailUrl` (a rendition), `uploadDate`,
  `duration`, `contentUrl` or `embedUrl`, `transcript`.
- **Key moments**: chapters the editor sets (time and title) become `hasPart` `Clip` items.
- **Video sitemap**: `video:video` entries for posts whose main content is a video.
- **Transcripts** are on the page (collapsed, in the HTML); **captions** are WebVTT files on the video.
- Storage reads a video's duration, size and a poster frame ([dependencies.md](dependencies.md)).
- Podcasts (`post.podcast`, `PodcastSeries`, RSS feeds per series) are a later design.

## Rich results

Google has narrowed its rich results; these are the ones worth it for a newsroom:

| Kind | Markup | Google shows |
| --- | --- | --- |
| Critic reviews (`post.review`) | `Review` with `itemReviewed` and `reviewRating` | Review stars |
| Recipes (new starter **`post.recipe`**) | `Recipe`: ingredients, steps, times, nutrition, image | Recipe cards |
| Events (new starter **`post.event`**) | `Event`: dates, place, offers, organizer | Event listings |
| Video, live | As above | Video and live badges |
| FAQ, how-to | Still written (Bing and AI answers read them) | Not in Google (FAQ only for authoritative sites) |

The rule **"rich result incomplete"** warns when a kind's required properties are missing (a recipe without an image,
an event without a start date), from the same requirement data the tests use ([operations.md](operations.md)).

## Paywall (hook)

Designed now, built when subscriptions exist: a **`paywall`** boundary node in displays marks where gated text starts;
the renderer writes `isAccessibleForFree: false` and a `hasPart` `WebPageElement` with the gated part's `cssSelector`,
so Google doesn't treat the gate as cloaking.

## Starter policy

| Rule | Level |
| --- | --- |
| Image without alternative text; lead image under 696 px | Blocks |
| No headline, or no description | Blocks |
| Lead image under 1200 px | Warning |
| Title over 580 px; Google News headline over 110 characters | Warning |
| Description outside 50–160 characters / over 920 px | Warning |
| Duplicate title or description | Warning |
| `about` concept not in the title's first half, or not in the first paragraph | Warning |
| Title style (caps, "!!", clickbait) | Warning |
| Body under the kind's minimum; long stretch without a subheading; long paragraph | Warning |
| No internal link; too many external links; empty link text | Warning |
| Strong keyword match left out | Warning |
| Slug over 75 characters | Warning |
| A translation without its own headline, description or slug | Warning |
| No author; rich result incomplete | Warning |
| Heading problems on the rendered page (more or fewer than one `<h1>`, skipped levels) | Warning |
