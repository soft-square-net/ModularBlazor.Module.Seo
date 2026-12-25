# Checks (wave 3a)

Status: **built**. How Module.Seo checks a post's page against the tenant's policy ([policy.md](policy.md)), with the
rules of [page-rules.md](page-rules.md).

## Contents

- [When checks run](#when-checks-run)
- [How a post is checked](#how-a-post-is-checked)
- [POST /check](#post-check)
- [The publish check](#the-publish-check)
- [Built-in rules](#built-in-rules)
- [Measuring text](#measuring-text)
- [Glyph widths](#glyph-widths)
- [Existing tenants](#existing-tenants)
- [Not checked yet](#not-checked-yet)
- [Rich results](#rich-results)
- [Post kind defaults](#post-kind-defaults)

## When checks run

On save, before publishing, and on Validate; never while the editor types. The SEO panel ([panel.md](panel.md)) calls
`POST /api/seo/check` when it opens, after a save and on Validate. Content's publish step asks the module's `IPublishCheck` (key `seo`) before it publishes.

## How a post is checked

`PostChecker` (UseCases/Checks):

1. Reads the post from Content (`GET /api/content/posts/{id}`) **as the caller**: their `Authorization` and `X-Tenant`
   go with the request (`SeoGateway`, Infrastructure/Http). A post they may not read is "not found".
2. Applies the language's translation overlay (`PostLanguage`): parents first, the most specific last. The original
   language is the one Content says the post is written in (`language`: a post that names none is in the tenant's default
   language); from a Content that does not say, the root's `inLanguage`, else `en`. A language with no translation is a bad request.
3. Reads the current policy (`PolicyReader`) and resolves each rule for the post kind and the policy language (the
   culture's primary subtag: `ar-EG` → `ar`).
4. Renders the page with `soft.square.net.DynamicFields.Rendering` (`DisplayPageRenderer`, display `full`, page mode,
   preview), with the fields and displays from DynamicFields and the image sizes from Storage.
5. Runs every rule that is not off on the rendered page (`PageFacts`, read with AngleSharp) and on the post's values.

The values are read as their fields' value rules leave them (DynamicFields, `docs/field-rules.md`), with the same rules
engine the renderer uses: a value its "show when" rule hides is empty, whatever is stored for it (a hidden description
is a missing description), and a calculated value is the computed one. `translation-complete` does not ask for a
translation of a value that is calculated, or hidden in that language.

Results are kept in memory for `Seo:CheckCacheMinutes` (5), keyed by tenant, post, version, language, policy version
and the message language. A new save (a new version) or a new policy version is checked afresh.

A rule that throws is left out and noted (`notes`); the others still run. Legacy posts (`legacy.basic`) have no
DynamicFields kind: the check is a bad request, and the publish check passes them.

## POST /check

```http
POST /api/seo/check
{ "postId": "42", "version": 3, "culture": "ar" }
```

`version` is the one the editor has open (a note says so when it is not the current one, which is what is checked);
`culture` defaults to the original language.

```jsonc
{
  "policyVersion": 4,
  "post": { "id": "42", "version": 3, "culture": "ar", "kind": "post.news" },
  "passed": false,                        // false when any finding is at "blocks"
  "findings": [{
    "rule": "lead-image-alt",
    "level": "blocks",                     // "warning" | "blocks"
    "message": "The lead image has no alternative text.",
    "fix": "Describe what the image shows.",
    "where": { "content": null, "property": "imageAlt", "culture": "ar" },
    "measure": null                        // or { "value": 640, "limit": 696, "unit": "pixels" }
  }],
  "notChecked": ["about-in-title", "…"],  // on in the policy, no checker yet
  "notes": [],
  "checkedAt": "2026-12-02T09:00:00Z"
}
```

Findings: blocks first, then in the catalog's order. Messages are in Arabic when the request's UI culture is Arabic.

| Status | When |
| --- | --- |
| 200 | Checked |
| 400 | Bad post id or culture, a legacy post, a language the post has no translation into |
| 401 | Signed out |
| 404 | No such post, or the caller may not read it |
| 503 | Content or DynamicFields did not answer |

## The publish check

`SeoPublishCheck` implements the platform's `IPublishCheck` (Platform 1.0.0-preview.19), declared in the manifest as
`new ModuleProvider(ProviderContracts.PublishCheck, "seo")`. For each language published it runs the same check and maps
each finding to a `PublishFinding` (rule, level, message, fix, where). A finding at **blocks** stops publishing. When
Content or DynamicFields does not answer, it throws, so the host counts the check as not answering (its own rule
decides what that means); a legacy post passes.

## Built-in rules

`BuiltInPageRules` (UseCases/Checks/Rules). Limits are the starter policy's; each tenant's policy sets its own.

| Rule | Starter | What it checks |
| --- | --- | --- |
| `headline-required` | blocks | The post has a headline |
| `title-width` | warning | The SEO title (else the headline) fits 580 px at 20 px Arial |
| `news-headline-length` | warning | A news headline is at most 110 characters |
| `description-required` | blocks | The post has a description |
| `description-length` | warning | 50–160 characters (Arabic 60–200) and at most 920 px at 13 px |
| `lead-image-alt` | blocks | The lead image has alternative text |
| `image-alt` | blocks | Every image in the body has alternative text (its own, else Storage's); a video's thumbnail needs none, as it is the player's poster |
| `image-alt-quality` | warning | Not the file name, at most 125 characters, not "image of" / "صورة", not the caption again |
| `lead-image-min-width` | blocks | The lead image is at least 696 px wide |
| `lead-image-width` | warning | The lead image is at least 1200 px wide |
| `lead-image-required` | warning | The post has a lead image |
| `og-set` | warning | The Open Graph card: title ≤ 90, description ≤ 200 characters, image ≥ 1200 px |
| `x-set` | warning | The X card: title ≤ 70, description ≤ 200 characters, image ≥ 600 px |
| `body-min-words` | warning | Minimum words per kind: news 150, article 300, review 400, others the rule's (0 = skip) |
| `subheading-gap` | warning | At most 300 words without a subheading |
| `paragraph-length` | warning | At most 150 words in a paragraph |
| `heading-structure` | warning | One h1 on the page; heading levels do not skip |
| `slug-length` | warning | The language's slug is at most 75 characters |
| `rich-result-complete` | warning | The post kind's rich result has every property Google requires ([Rich results](#rich-results)) |
| `translation-complete` | warning | A translation has the headline, description, SEO title, social texts and slug the original has |

The social cards fall back as the renderer does: `ogTitle` → `seoTitle` → `headline`, `xTitle` → the Open Graph title, and
the same for descriptions and images (`ogImage`/`xImage` → the lead image).

Body text is what the rendered page prints for body properties (the root's `body`, rich text, and schema `text` or
`articleBody` in blocks); headers, footers, figure captions and the renderer's role elements (title, byline, date,
lead image) are left out. The rich-text sanitizer turns an `h1` in the body into `h2`, so a second `h1` can come only
from a display.

## Measuring text

`TextMeasure` (Core/Checks) adds up Arial's advance widths: titles at 20 px (Google's desktop title), descriptions at
13 px (160 English characters ≈ 915 px, Google's 920). Arabic letters take their **joined** width when they join the
next letter and their **isolated** width otherwise, so an Arabic headline is measured as it is drawn: about 0.35 em a
character against 0.44 for English. Marks (harakat) and zero-width characters take no width. A character with no
entry takes 0.6 em (an emoji 0.9 em).

Words are white-space separated; a token of punctuation only is not a word. Characters are text elements (a letter with
its marks is one).

## Glyph widths

`GlyphWidths.cs` (Core/Checks) is generated: thousandths of an em, from Arial, measured with GDI's text renderer at
1000 px. Latin: each character between two "H"s. Arabic: each letter between two tatweels (joined) and between two
"H"s (isolated). To regenerate, on Windows:

```powershell
powershell -File tools/glyph-widths.ps1 > glyphs.txt
```

and paste the entries into the two dictionaries.

## Existing tenants

A policy seeded before 3a has no Arabic description limits. When the module is next activated for the tenant,
`StarterPolicyUpgrader` (run by the tenant initializer after the seeder) saves them as the policy's next version, by
`seo:starter` with the comment "The starter limits per language (Arabic descriptions)", and announces it like any save.
It adds only the limits the tenant's own Arabic override does not set, leaves out a rule the policy leaves out, and runs
once: not when version 1 already had the limits, and not after it has saved its version.

## Not checked yet

On in the starter policy but with no checker in this wave; listed in `notChecked`: `duplicate-title`,
`duplicate-description` (need a search over other posts), `about-in-title`, `about-in-first-paragraph`,
`keywords-in-title`, `strong-match-missing` (need concepts), `title-style`, `internal-link`, `external-links`,
`link-text` (need the site's hosts), `author-required` (needs users), `noindex-in-news`.

## Rich results

`rich-result-complete` warns once for each property Google requires for the post kind's rich result that the page's
data lacks. The requirements are DynamicFields', not copied here: the check sends the post's tree, with the value rules
applied, to `POST /api/dynamicfields/content/rich-result` as the caller. Recommended properties are not reported, and a
kind with no rich result says nothing. With a DynamicFields that does not have the route (or that does not answer) the
rule is listed under `notChecked`.

## Post kind defaults

A post kind can have default templates for the SEO title, the meta description and the share card's title, description
and fallback image (DynamicFields, `docs/seo-defaults.md`: tokens such as `{headline} | {site}`). The page's head uses
them when the post has no value of its own, so the checks do too. For `title-width`, `description-required`,
`description-length`, `og-set` and `x-set` the check sends the post's tree, language and site name to
`POST /api/dynamicfields/content/seo-defaults` as the caller, and the rules read the values it resolves:

- A post's own value always wins and is checked as before.
- A post that relies on a default is not missing that value: no `description-required` finding, and no "no image"
  finding when the kind's fallback image fills the card. The kind's image is measured like the post's.
- A default that resolves too long (or too short) gets the usual finding. The message names the template, and the fix
  is to write the post's own value or change the kind's default in DynamicFields.
- `title-width` measures the whole title a default writes (with the site name, if the template has `{site}`), because
  that is the title the page shows.

A DynamicFields without the route (or one that does not answer) leaves the post's own values to be checked, as before
the defaults, and a note says so. DynamicFields owns the templates and the tokens; this module keeps no copy.
