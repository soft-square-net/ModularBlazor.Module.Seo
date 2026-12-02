# Keyword links: `Seo.Linking` (as built)

Wave 5d of [the rollout](rollout.md): the library that adds keyword links to a post's rendered body
([design.md](design.md#keyword-links)). Wave 6c calls it through DynamicFields' body hook (wave 5b) in every render:
see [links.md](links.md).

## Contents

- [What it does](#what-it-does)
- [Calling it](#calling-it)
- [Matching](#matching)
- [Arabic](#arabic)
- [Where it never links](#where-it-never-links)
- [Targets](#targets)
- [The limit](#the-limit)
- [The HTML](#the-html)
- [The policy's settings](#the-policys-settings)
- [Wired in wave 6c](#wired-in-wave-6c)

## What it does

Given the rendered body, the post's culture, its concepts (id, label and alternative labels in that language, slug,
`sameAs`), the tenant's settings and the post's own switch and exceptions, it returns the body with links:

- on whole-word matches of the labels, **longest label first**;
- on the **first occurrence** of each concept that can be linked, up to the policy's links per post;
- never inside a heading, a link, a quotation, a caption or code;
- to the concept's **tag page** (tag prefix + slug), or without tag pages (or without a slug) to its **first
  `sameAs`** with the policy's `rel`; a concept with neither is not linked;
- with the `keyword-link` class and the concept's id in `data-concept-id`;
- skipping the concepts in `keywordLinkExceptions`, and doing nothing when the policy or the post's `keywordLinks`
  turns links off.

`src/Seo.Linking` is a plain library and its own package (`soft.square.net.Seo.Linking`), with no dependencies beyond
the BCL, so Content, ContentDesigner, Site, the Readers service and Module.Seo's check can all reference it.

It is published by `.github/workflows/linking-package.yml`: a `v*` tag (`v1.0.0-preview.1` → package version
`1.0.0-preview.1`) or a manual run tests, packs and pushes it to the soft-square-net GitHub Packages feed (and to
nuget.org when `NUGET_API_KEY` is set). Other runs pack a `1.0.0-ci.<run>` package kept as an artifact only.

## Calling it

```csharp
var request = new KeywordLinkRequest(
    Culture: "ar",
    Concepts: [new KeywordLinkConcept("q85", "القاهرة", ["القاهره"], Slug: "cairo", SameAs: ["https://www.wikidata.org/wiki/Q85"])],
    Settings: new KeywordLinkSettings(Enabled: true, MaxLinks: 10, Rel: "nofollow", TagPrefix: null),
    PostKeywordLinks: true,            // the post's keywordLinks SEO value
    Exceptions: ["q42"]);              // the post's keywordLinkExceptions

// A whole body:
KeywordLinkResult result = KeywordLinker.Link(bodyHtml, request);   // result.Html, result.Links

// A body that comes in pieces (a renderer's rich text, one value at a time), in page order:
var session = KeywordLinker.Begin(request, ownLinks: KeywordLinker.CountOwnLinks(wholeBodyHtml));
string html = session.LinkHtml(pieceHtml);   // or session.LinkText(plainText): encoded, then linked
```

A session keeps the concepts already linked and the links left from one piece to the next; one session per post
render. `Link` is `Begin` + `LinkHtml` on the whole body, counting its own links first.

## Matching

Text and labels are folded the same way before they are compared (`TextFold`):

- case is ignored (the culture's lower case);
- runs of white space, no-break spaces included, are one space;
- Arabic tashkeel, the superscript alef, the tatweel, the soft hyphen and zero-width characters are ignored;
- letters often written for each other are one: أ إ آ ٱ → ا, ى → ي, ة → ه (and the Persian ya and kaf), the curly
  apostrophe → `'`.

A match is a **whole word**: the character before it and the one after it are not letters, digits or combining marks
(punctuation ends a word: `Egypt's`, `(Egypt)`, `Egypt-based` all match `Egypt`). A word may run across inline markup,
so `<b>Cairo</b>an` is not a match for `Cairo`; block elements and `<br>` end a word. A match never crosses a tag.

At each word start the **longest label** that matches wins; then the scan moves past it. The match that starts first
wins over a longer one that starts later (`New York Times` with `New York` and `York Times`: `New York`). Words a
concept takes are not offered to shorter labels even when that concept is not linked there (already linked, an
exception, nowhere to link): the second `New York Times` does not get a `New York` link inside it. Two concepts with
the same label: the first one in the request has it.

## Arabic

Arabic writes some particles joined to the next word. An Arabic label (one whose first letter is Arabic, whatever the
post's culture) also matches after them:

| Label | Also matches |
| --- | --- |
| with the article (`القاهرة`) | `و ف ب ك` and `وب وك فب فك` before it (`والقاهرة`, `بالقاهرة`); `ل` takes the article's alef: `للقاهرة`, `وللقاهرة`, `فللقاهرة` |
| without it (`مصر`, `اقتصاد`) | `و ف ب ك ل` and `وب وك ول فب فك فل` before it (`بمصر`, `ولمصر`); and with the article (`الاقتصاد`, `بالاقتصاد`, `للاقتصاد`) |

- Only labels of **three letters or more** take a proclitic, so a short label is not found inside another word
  (`حر` does not match `بحر`).
- **Suffixes are never stripped**: `مصر` does not match `مصري` or `مصريون`; a concept that should match its adjective
  lists it as an alternative label.
- The link wraps the **whole written word**, proclitic included (`<a>بالقاهرة</a>`), so no join between Arabic letters
  is cut by the link's markup.
- A word cut by markup (`و<em>الجيزة</em>`) is not linked: a link can not wrap it whole.

Without the proclitics, most Arabic mentions would never match: `في القاهرة` links, `بالقاهرة` would not. A
stemmer would find more (plurals, suffixes) but also link words that are not the concept; the proclitics are a closed
list and safe.

## Where it never links

Inside `h1`–`h6`, `a`, `blockquote`, `q`, `cite`, `figcaption`, `caption`, `code`, `pre`, `kbd`, `samp`, `var`,
form controls (`button`, `select`, `option`, `textarea`, `label`), `svg`, `math`, `template`, `script`, `style`,
`noscript`, `iframe`, `object`; inside any element with `data-keyword-links="off"`; and never in attributes or
comments. A concept mentioned first in a heading is linked at its first mention in the text.

## Targets

- **Tag page**: the policy's tag prefix and the concept's slug, escaped (`/tag` + `القاهرة` →
  `/tag/%D8%A7%D9%84...`). No `rel`: it is the site's own page.
- **`sameAs`**: the concept's first absolute http(s) address, with the policy's `rel` (`nofollow` in the starter
  policy). Used while the tenant has no tag pages (`tagPrefix` null), and for a concept without a slug.

## The limit

The policy's **links per post** is shared with the post's own links, which count first ([operations.md](operations.md),
"Link budget"): a body with 3 links of its own and a limit of 10 gets at most 7 keyword links. `Link` counts them in
the body; a session is given the count (`CountOwnLinks` over the whole body). Keyword links already in the body (the
linker ran before) count too, and their concepts are not linked again, so running it twice adds nothing.

## The HTML

The body is **copied as it is**: the linker only inserts `<a …>` and `</a>` around words of one text node. Markup it
does not know, odd case, unquoted attributes, character references (`&amp;`, or Arabic written as `&#x627;`) and broken
fragments all stay byte for byte; nothing is re-serialized. When nothing is linked, the same string comes back. Its
small scanner (`HtmlScanner`) reads tags, attributes, comments and raw-text elements; it does not build a tree.

The link: `<a href="/tag/cairo" class="keyword-link" data-concept-id="q85">Cairo</a>`, or for `sameAs`
`<a href="https://www.wikidata.org/wiki/Q85" class="keyword-link" data-concept-id="q85" rel="nofollow">Cairo</a>`.
Attribute values are encoded.

## The policy's settings

The policy document has a `linking` section ([policy.md](policy.md#keyword-links)): `enabled`, `maxLinks` (0–100),
`rel` and `tagPrefix`. Starter: on, 10, `nofollow`, no tag pages. `GET /api/seo/policy/resolve` returns them, so a
renderer (or Content, which carries them on the public post) passes them to the library as `KeywordLinkSettings`.

## Wired in wave 6c

As built: [links.md](links.md) (`Seo.Linking.Rendering`'s `KeywordLinkProcessor`). The notes it was built from:


- **The body hook** (DynamicFields wave 5b) hands rendered rich text to a caller, outside the skip zones. The adapter
  is one line per piece: `session.LinkHtml(piece)` (or `LinkText` if the hook hands plain text), with one session per
  render started from the public post's concepts and linking settings. The library skips the same zones itself, so it
  is safe whatever the hook passes.
- The concepts come from Content's public post (wave 5c: labels per language): the adapter picks the post culture's
  label and alternative labels into `KeywordLinkConcept`.
- `result.Links` (or `session.Links`) lists what was linked, for the link graph.
- The check renders with the links, so `internal-link` and `external-links` see them.
