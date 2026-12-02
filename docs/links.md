# Links on the page, the link graph, cornerstones, related posts (as built)

Wave 6c of [the rollout](rollout.md). The design is in [design.md](design.md#keyword-links); the library that finds
keyword links is in [linking.md](linking.md).

## Contents

- [Keyword links in every render](#keyword-links-in-every-render)
- [`Seo.Linking.Rendering`, for the hosts](#seolinkingrendering-for-the-hosts)
- [The check](#the-check)
- [The link graph](#the-link-graph)
- [Cornerstones](#cornerstones)
- [`seo.related`](#seorelated)
- [API](#api)
- [What other repos still wire](#what-other-repos-still-wire)

## Keyword links in every render

`Seo.Linking` runs through DynamicFields.Rendering's body hook (`IRichTextProcessor`, preview.2): one processor,
`KeywordLinkProcessor`, keeps one `KeywordLinkSession` per render in the render's state, so a concept is linked once
per page however many rich-text pieces the body has, and links the editor wrote count against the limit
(`KeywordLinker.CountOwnLinks` over every string value of the post). The hook only hands over the body's rich text;
headings, links, quotations, captions and code are skipped by both the hook and the library.

The request comes from Content's public post (Content #38): its `concepts` (labels per language, `sameAs`, how the post
names each one) and `linking` (the policy's `enabled`, `maxLinks`, `rel`, `tagPrefix`, and the kinds of concepts to
link). The names are the page language's (an exact match, else the primary language: `ar-EG` reads `ar`); a concept
without a name in that language is not linked. The post's own switch `keywordLinks: false` turns links off;
`keywordLinkExceptions` lists concept ids never linked on this post.

- **Targets**: the tag page (`{tagPrefix}/{slug}`) when the policy has a tag prefix, else the first `sameAs`.
  `rel` is the policy's (`nofollow` by default) and stays on `sameAs` links.
- **No language token in links.** A tag page is `/tag/cairo` for every language; the site adds its language
  subfolder where it has one.

## `Seo.Linking.Rendering`, for the hosts

A small library and package (`soft.square.net.Seo.Linking.Rendering`) any renderer references: Content's public
render, ContentDesigner's studio, Site, and this module's check. It runs in Blazor WebAssembly too.

```csharp
services.AddSeoRendering();                 // the scope and the keyword link processor
services.AddSeoRelatedPosts("seo");         // seo.related asks GET /api/seo/related through this HttpClient

// before rendering a post (scoped per render):
var scope = sp.GetRequiredService<SeoRenderScope>();
scope.KeywordLinks = KeywordLinkRequests.FromPublicPost(publicPost, culture);   // null: no links
scope.PostId = publicPost.GetProperty("id").ToString();
```

`SeoRenderScope` also carries the post's concepts and section for `seo.related`, or a host's own `Related` list
(then nothing is fetched). After the render, `scope.LinksAdded` lists the links added.

## The check

`POST /api/seo/check` renders with keyword links: the concepts the post names (every Keyword-kind value, with the
value's name as how it names them) are read from Keywords (`GET /api/keywords/concepts/{id}`, five minutes' cache;
retired concepts and hidden labels left out), with the policy's linking settings. Keywords not answering is not a
failure: the page is checked without keyword links and a note says so. The result's `keywordLinks` lists what was
linked.

`displays=draft` (query or body) renders with the display drafts, for the studio (the SEO panel in the studio's dock
sends it); such a check is never cached.
Anything other than `published` or `draft` is refused. The publish check always uses the published displays.

## The link graph

Kept from Content's events (`content.post.published`, `.updated`, `.unpublished`, subscribed in the manifest), per
tenant, in `seo.posts`, `seo.post_pages`, `seo.post_concepts`, `seo.links` and `seo.cornerstones`.

- **Published or updated**: the public post is read (concepts, the `cornerstone` value), and its page is rendered by
  Content per language (`/render?culture=`) — so the graph holds what readers get, keyword links included once
  Content wires the hook. Every link in the body is kept (href, the site path, anchor text, keyword or not, concept,
  `rel`), except the `seo.related` list and links to the page itself. Internal links point at the post published at
  that path; links other posts had to this post's paths point at it now.
- **Older events are dropped** (Content's version only grows); a newer one replaces the post's pages, concepts and
  links.
- **Unpublished**: links to the post are marked `gone`, its rows go, and a cornerstone set from its value goes.
- Links are internal when relative or on a profile's primary host. Paths are compared without host, query, fragment
  and trailing slash, decoded (Arabic paths read as Arabic). Paths over 600 characters are not kept as pages (index
  limits on MySQL and SQL Server).

## Cornerstones

A cornerstone is a post others should link to (wave 7b's link suggestions start from them). Marked per tenant, by an
editor (`seo.cornerstones`) or by the post's own `cornerstone` value. An editor's mark outlives the post's value and
unpublishing; a mark from the post's value follows it. Only published (indexed) posts can be marked.

## `seo.related`

A custom display node (`[assembly: DisplayNode("seo.related", ...)]`): place it in a display and it lists the
post's related posts. Pinned posts first, in their order (`relatedPinned`); never hidden ones (`relatedHidden`) or the
post itself; then posts sharing concepts — more shared first, then the same section (primary category), then the
newest. Only posts with a page in the page's language are listed, with that page's title and address. `options.limit`
(default 5, at most 20); the node's label is the title, else "Related" / "اقرأ أيضًا". It writes nothing when there is
nothing to list, and keyword links never enter it.

## API

| Route | Who | |
| --- | --- | --- |
| `GET /api/seo/links/{postId}` | members | the post's links in the graph, and the links to it |
| `GET /api/seo/related?post=&concept=&pinned=&hidden=&section=&limit=&culture=` | anyone | related posts, as `seo.related` lists them |
| `GET /api/seo/cornerstones?concept=` | members | the cornerstones, newest mark first |
| `PUT /api/seo/cornerstones/{postId}` | `seo.cornerstones` | mark (body: `{ "note": "…" }`) |
| `DELETE /api/seo/cornerstones/{postId}` | `seo.cornerstones` | unmark |

Link suggestions (`GET /api/seo/links/suggest`) and the orphan report are in [suggestions.md](suggestions.md).

## What other repos still wire

- **Content**: reference `Seo.Linking.Rendering`, call `AddSeoRendering()` and `AddSeoRelatedPosts(...)`, fill
  `SeoRenderScope` from the public post before the public render. Until then the public page has no keyword links
  (the graph keeps the editors' own links).
- **ContentDesigner**: the same in the studio's preview. The studio's checks already ask for drafts: the SEO panel in
  its dock passes `displays=draft` ([panel.md](panel.md), `Displays`).
