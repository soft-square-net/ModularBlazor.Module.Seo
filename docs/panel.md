# The SEO panel (wave 4a)

Status: **built**. The panel editors see beside a post: its SEO values, the results of the SEO check
([checks.md](checks.md)) with "go to" links, **Validate**, and a search-result and social-card preview. It ships in the
client module (`soft.square.net.Module.Seo.dll`, `Panel/`, with `soft.square.net.DynamicFields.Rendering.dll` beside it
for the [value rules](#value-rules)). ContentDesigner's studio and Content's post page host it.

## Contents

- [What it shows](#what-it-shows)
- [Value rules](#value-rules)
- [When it checks](#when-it-checks)
- [The contract](#the-contract)
- [Hosting with a reference](#hosting-with-a-reference)
- [Hosting without a reference](#hosting-without-a-reference)
- [Reading and saving the values](#reading-and-saving-the-values)
- [Measuring](#measuring)
- [Open points](#open-points)

## What it shows

One column, narrow enough for a studio dock, in sections that fold:

| Section | What |
| --- | --- |
| Bar | **Validate**; a summary chip ("Blocks publishing: 2 · Warnings: 1", "Ready to publish"); the language when the post has several |
| Check results | Each finding with its level, message, fix and measure (`812 / 580 pixels`), blocks first, then in the catalog's order; a **Go to** link per finding that names a place; the post version and policy version checked; the rules not checked yet |
| Search result | The publication's name (the publication profile), the address (`site host › prefix › slug`: the site's host as `GET /policy/resolve` names it, `siteHost`, from the publication profile or the tenant's host names; "(site address)" when none is known), the title (SEO title, else headline) and the description, cut where a search result cuts them; a bar for each width against the policy's limit; the description's characters against its limits |
| SEO values | SEO title, description, canonical address, `noindex`. A text field lists the findings about it and is outlined in the worst level's colour |
| Social cards | Open Graph and X tabs: a card preview with the fallbacks applied (which value the title and image come from), characters against the policy's limits, the set's title, description and image (picked with the platform's asset picker) |
| Save | **Save SEO values** and **Discard changes**, only when the caller may edit the post now |

Texts and previews run right to left in Arabic (the panel sets `dir` and `lang` from the language shown); the panel's
own texts are in English and Arabic (`i18n/ar.json`).

In a **translation**, the texts are that language's own: an empty text shows the inherited one as a placeholder (the
parent language's, else the original's), as readers get it. The canonical address, `noindex` and the images are the
same in every language and are changed in the original language.

## Value rules

A post kind's fields can hide a value with a "show when" condition or calculate it with a formula (DynamicFields'
`docs/field-rules.md`). The previews, and the placeholders of the texts left empty, read the post as those rules leave
it, like the page and the checks:

- a value its condition hides is empty, whatever is stored for it, so the usual fallback applies (a hidden `ogTitle`
  gives the search title, a hidden social image the lead image). A hidden headline leaves no title: the post's own
  title, which Content keeps in step with the headline, does not stand in for it;
- a calculated value is the computed one, whatever is stored for it;
- the rules read the values in the language shown, with what is being typed.

The form is not affected: it shows and saves the stored values, so a save never takes a hidden value out.

The panel reads the rules from the field version the post is made with, as the caller
(`GET /api/dynamicfields/fields/{key}/versions/{version}`, once per version), and applies them with DynamicFields' own
engine, `soft.square.net.DynamicFields.Rendering.dll`, shipped beside the module's assembly. Without that assembly, or
without an answer from DynamicFields (not installed, or the caller lacks `dynamicfields.read`), the previews show the
values as stored.

## When it checks

Checks run on save and on Validate, never while the editor types ([rollout.md](rollout.md), "Decisions"):

- when the panel **opens** for a post (and when the language changes): one check, which the server answers from its
  five-minute cache when the version was just checked;
- after **the panel saves** the SEO values;
- after **the host saves** the post: the host passes the new `Version`, or bumps `CheckRequest`;
- on **Validate**.

The previews and counters follow the typing; they measure in the browser and call nothing.

## The contract

`soft.square.net.Module.Seo.Panel.SeoPanel`. Every parameter is a BCL or Blazor type, so a host can mount it without
referencing this module (with `DynamicComponent` and a type it resolves at run time).

| Parameter | Type | Meaning |
| --- | --- | --- |
| `PostId` | `string?` | Content's post id. Required |
| `Version` | `int?` | The version the host has open. A new value (the host saved) reads the post again and checks it. Null: the current version |
| `Culture` | `string?` | The language shown and checked (`ar`, `en-GB`). Null: the post's original language |
| `GoTo` | `EventCallback<string>` | "Go to" on a finding whose place is outside the panel. The location as text (below; the page-context form is JSON). Without a handler, only findings about the panel's own values get the link |
| `Saved` | `EventCallback<int>` | The panel saved the SEO values; the post's new version. Read the post again |
| `HostHasChanges` | `bool` | The host has unsaved changes: the panel does not save and says "Save the post first" |
| `ReadOnly` | `bool` | Show without editing; checks and previews still work |
| `CheckRequest` | `int` | Any new value checks now (a host whose save does not change `Version`) |
| `HostReloadsOnSave` | `bool` (true) | False for a host that does not listen to `Saved`: after a save the panel says the page shows the version before |
| `Displays` | `string?` | `draft`: the check renders with the display drafts (the studio's dock passes it, so a design change shows before it is published); null: the published displays |

Methods, for a host that holds a reference (`@ref`): `CheckAsync()` (Validate) and `ReloadAsync()` (read the post
again and check).

**Locations.** A finding's `where` becomes `property` for the post's own values (`headline`, `imageAlt`, `body`,
`slug`) or `{content node id}/{property}` for a value in a nested content (node ids hold no `/`).
`SeoLocation.Parse` reads it back. Findings about the panel's own values (`seoTitle`, `description`, `ogTitle`,
`ogDescription`, `ogImage`, `xTitle`, `xDescription`, `xImage`, `canonical`, `noindex`) move focus inside the panel
and are not raised.

## Hosting with a reference

```razor
<SeoPanel PostId="@post.Id.ToString()" Version="@post.Version" Culture="@language"
          HostHasChanges="@dirty" GoTo="FocusValue" Saved="ReloadPostAsync" />
```

## Hosting without a reference

The module declares the panel twice in `ModuleInfo.cs`, as the platform's shell contributions, mounted through the
host's panel root component with `SeoPostPanel`, which speaks the page context (`IPageContext`) instead of parameters:

```csharp
[assembly: DockPanel("seo", "SEO", typeof(SeoPostPanel), ForStudio = "contentdesigner.designer",
    ForContext = new[] { "content.post" }, Area = "right", Icon = "search-check", Order = 20)]
[assembly: ContextPanel("post-panel", "SEO", typeof(SeoPostPanel), ForRoutes = new[] { "contents/posts/*" }, ...)]
```

So the studio's Designer dock (beside the canvas, Properties and Toolbox) lists it with no code of its own and knows it
by the local id `seo`; Content's post page (`/contents/posts/{id}`) gets it beside the page by its route. Without
Module.Seo the studio lists nothing and sets none of the keys.

`SeoPostPanel` reads the post id from `ContributionContext.ContextValue`, else the page-context key `content.post`,
else Content's route. The other keys (`SeoPanelContext`).

**The ContentDesigner studio** (its contract for wave 4b, ContentDesigner PR #32, `Studio/SeoPanelHost.cs`):

| Key | Direction | Value |
| --- | --- | --- |
| `contentdesigner.saved` | studio → panel | `{postId}:{n}` after every save that changes the page: the panel reads the post again (keeping what is being typed) and checks it |
| `contentdesigner.culture` | studio → panel | The language shown (BCP 47); none: the post's own language |
| `contentdesigner.unsaved` | studio → panel | `{postId}` while the studio has unsaved edits: the panel does not save its values and asks to save the post first |
| `seo.goto` | panel → studio | JSON `{"postId":12,"content":"…","property":"headline","n":3}`: `content` (a node id) and `property` optional, `n` differs per request. The studio selects the place, focuses the value in Properties, and clears the key |
| `seo.saved` | panel → host | The panel saved the SEO values: the post's new version (set and cleared at once). The studio also catches up from Content's events |

**Content's post page** (a proposal; Content sets none of them yet):

| Key | Direction | Value |
| --- | --- | --- |
| `content.post` | host → panel | The post id |
| `content.post.version` | host → panel | The version open; a new value reads the post again and checks it. Setting it says the host selects places on `seo.goto` and reads the post again on `seo.saved` |
| `content.post.culture` | host → panel | The language shown |
| `content.post.dirty` | host → panel | `true` while the host has unsaved changes |
| `seo.check` | host → panel | Any new value: the host saved; read again and check |
| `seo.goto`, `seo.saved` | panel → host | As for the studio |

Without either (Content's page today), results outside the panel get no "go to" link, and after a save the panel says
the page shows the version before.

## Reading and saving the values

The values stay on the post (design.md, "A post's SEO values"); Module.Seo stores none. The panel reads the post as
the caller, `GET /api/content/posts/{id}`, and saves through Content:

- the original language: `PUT /api/content/posts/{id}` with the post's `version`, `title`, `body` and its document,
  with only the changed values set on the root (an emptied text is removed, so the fallback applies again; an unchanged
  image keeps its shape);
- a translation: `PUT /api/content/posts/{id}/translations/{language}` with the language's whole overlay, the changed
  texts set on `$root` with DynamicFields' `sourceHash` of the original value (16 hex digits of SHA-256 over `s:` and
  the text), so the translation is current; an emptied text is removed.

Content checks the version, so a save over a newer version is refused (409: "Someone saved the post meanwhile") and
never lost. Saving needs Content's `actions.editValues` (original) or `actions.translate` (translation); without it the
values are read-only. The limits come from `GET /api/seo/policy/resolve?postKind=&language=` (the starter limits
when it does not answer); the preview images from Storage (`GET /api/storage/items/{id}/image`, the 1.91:1 rendition
about 600 px wide).

## Measuring

The search-result preview measures with the very source the rules use: `TextMeasure.cs` and `GlyphWidths.cs`
(Core/Checks) are compiled into the client module as well (`SEO_CLIENT`, namespace `soft.square.net.Module.Seo.Measuring`),
so a title the preview shows as fitting is one the `title-width` rule passes. Titles at 20 px, descriptions at 13 px;
a text too wide is cut after the last whole word that fits with " …", a single word between letters (a letter keeps
its marks). The social cards count characters as readers see them (text elements) and cut the same way.

## Open points

Listed as design questions in the PR:

- Content's post page shows the panel by route; it does not set the version, culture or dirty keys yet, so there the
  panel has "go to" only for its own values and, after saving, asks to reload the page.
- The panel saves the SEO values itself (a new version through Content). The studio catches up from Content's events
  (or `seo.saved`); while it has unsaved edits, the panel does not save.
- The panel checks once when it opens, served from the cache when fresh.
- A translated text whose original is empty is hashed as an empty text.
