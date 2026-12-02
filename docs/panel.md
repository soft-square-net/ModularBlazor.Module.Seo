# The SEO panel (wave 4a)

Status: **built**. The panel editors see beside a post: its SEO values, the results of the SEO check
([checks.md](checks.md)) with "go to" links, **Validate**, and a search-result and social-card preview. It ships in the
client module (`soft.square.net.Module.Seo.dll`, `Panel/`). ContentDesigner's studio and Content's post page host it.

## Contents

- [What it shows](#what-it-shows)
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
| Search result | The publication's name (the publication profile), the address (`primary host › prefix › slug`), the title (SEO title, else headline) and the description, cut where a search result cuts them; a bar for each width against the policy's limit; the description's characters against its limits |
| SEO values | SEO title, description, canonical address, `noindex`. A text field lists the findings about it and is outlined in the worst level's colour |
| Social cards | Open Graph and X tabs: a card preview with the fallbacks applied (which value the title and image come from), characters against the policy's limits, the set's title, description and image (picked with the platform's asset picker) |
| Save | **Save SEO values** and **Discard changes**, only when the caller may edit the post now |

Texts and previews run right to left in Arabic (the panel sets `dir` and `lang` from the language shown); the panel's
own texts are in English and Arabic (`i18n/ar.json`).

In a **translation**, the texts are that language's own: an empty text shows the inherited one as a placeholder (the
parent language's, else the original's), as readers get it. The canonical address, `noindex` and the images are the
same in every language and are changed in the original language.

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
| `GoTo` | `EventCallback<string>` | "Go to" on a finding whose place is outside the panel. The location as text (below). Without a handler, only findings about the panel's own values get the link |
| `Saved` | `EventCallback<int>` | The panel saved the SEO values; the post's new version. Read the post again |
| `HostHasChanges` | `bool` | The host has unsaved changes: the panel does not save and says "Save the post first" |
| `ReadOnly` | `bool` | Show without editing; checks and previews still work |
| `CheckRequest` | `int` | Any new value checks now (a host whose save does not change `Version`) |
| `HostReloadsOnSave` | `bool` (true) | False for a host that does not listen to `Saved`: after a save the panel says the page shows the version before |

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
[assembly: DockPanel("panel", "SEO", typeof(SeoPostPanel), ForStudio = "contentdesigner",
    ForContext = new[] { "content.post" }, Area = "right", Icon = "search-check", Order = 40)]
[assembly: ContextPanel("post-panel", "SEO", typeof(SeoPostPanel), ForRoutes = new[] { "contents/posts/*" }, ...)]
```

So the studio lists it among its panes (`IStudioPanels.For("contentdesigner", ["content.post"])`, id `seo:panel`)
with no code of its own, and Content's post page (`/contents/posts/{id}`) gets it beside the page by its route.

`SeoPostPanel` reads the post id from `ContributionContext.ContextValue`, else the page-context key `content.post`,
else Content's route. The other keys (`SeoPanelContext`):

| Key | Direction | Value |
| --- | --- | --- |
| `content.post` | host → panel | The post id (the studio sets it already) |
| `content.post.version` | host → panel | The version open; a new value reads the post again and checks it. **Setting it says the host speaks the contract**: it gets "go to" links for every place and reads the post again on `seo.saved` |
| `content.post.culture` | host → panel | The language shown; none: the original |
| `content.post.dirty` | host → panel | `true` while the host has unsaved changes |
| `seo.check` | host → panel | Any new value checks now |
| `seo.goto` | panel → host | "Go to": the location text above |
| `seo.saved` | panel → host | The panel saved; the post's new version |

The panel **sets `seo.goto` and `seo.saved` and clears them at once**: read them in the `IPageContext.Changed` handler
and ignore the change where the key is gone. For the studio (wave 4b):

```csharp
PageContext.Changed += () =>
{
    if (PageContext.Get("seo.goto") is { } location) SelectPlace(location);   // "headline" or "{nodeId}/{property}"
    if (PageContext.Get("seo.saved") is { } version) _ = session.CatchUpAsync();
};
// after opening the post, after every save, on a language switch, on edits:
PageContext.Set("content.post.version", session.Version.ToString(CultureInfo.InvariantCulture));
PageContext.Set("content.post.culture", session.Culture);
PageContext.Set("content.post.dirty", session.Dirty ? "true" : "false");
```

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
- The panel checks once when it opens, served from the cache when fresh.
- A translated text whose original is empty is hashed as an empty text.
