# Keyword suggestions, link suggestions, the orphan report (as built)

Wave 7b of [the rollout](rollout.md). The design is in [design.md](design.md), "Keyword suggestions"; this is what is
built, and where it differs.

## Contents

1. [Keyword suggestions](#keyword-suggestions)
2. [The sources](#the-sources)
3. [Merging and ranking](#merging-and-ranking)
4. [Kept per version, dismissed per post](#kept-per-version-dismissed-per-post)
5. [The rule "a strong match left out"](#the-rule-a-strong-match-left-out)
6. [The panel](#the-panel)
7. [Link suggestions](#link-suggestions)
8. [The orphan report](#the-orphan-report)
9. [API](#api)
10. [What other repos wire](#what-other-repos-wire)
11. [Left as built](#left-as-built)

## Keyword suggestions

A source is an `IKeywordSuggester` (the platform contract in `WebApi.Contracts.Keywords`): it gets a
`KeywordSuggestionRequest` (post id, version, culture, the concepts the post carries, `OnRequest`) and answers
`KeywordSuggestion`s: a concept id or a new name (with a type), a score from 0 to 1, the values it fits (`keywords`,
`about`, `mentions`) and the reasons, in the reader's language.

Module.Seo declares its own three sources in its manifest (`keyword-suggester` providers `seo.text`, `seo.together`,
`seo.section`), so the host's `IKeywordSuggesters` asks them with every other module's (Module.Ai's `ai`, wave 8b)
and returns each answer with the module, the key, and a problem if it failed. Where the host has no
`IKeywordSuggesters`, the service asks its own sources in process. A source that is on request only answers `[]`
unless `OnRequest` is set ("Suggest with AI").

`KeywordSuggestionService` (UseCases/Suggestions) reads the post as the caller (`PostChecker.ReadTextAsync`: the
published displays rendered with no keyword links, related posts or images, for the language asked), asks the
sources, merges the answers and keeps them.

## The sources

| Key | What | Score |
| --- | --- | --- |
| `seo.text` | **Text match**: the tenant's concepts (Keywords' list, with their other names) found in the headline, description and body, matched as the keyword linker matches them (`LabelIndex`, compiled in from `Seo.Linking`: case, Arabic proclitics and letter forms, the longest label first, whole words). | 0.45 headline + 0.15 description + 0.2 first paragraph + 0.08 per time in the body (at most 5), at most 1; below 0.15 is left out |
| `seo.together` | **Used together**: among the newest 300 published posts naming one of the post's concepts, a concept found in at least 2 of them. | the share of those posts, at most 0.75 |
| `seo.section` | **Section**: among the newest 200 published posts of the post's section (the primary category, else the index's), a concept in at least 15% of them; the section needs 3 posts. | the share, at most 0.6 |

Reasons: "In the headline", "In the description", "In the first paragraph", "N times in the body", "Used with
Cairo in 3 posts", "Used in 3 of the last 4 posts in this section", in Arabic too.

The value a concept fits: the text match says `about` for a concept in the headline and the first paragraph,
`mentions` for a person, place or organization, else `keywords`. The suggestion names the post's Keyword value of that
fit, else its `keywords` value (`Value`; `Values` lists the post kind's Keyword values).

## Merging and ranking

`SuggestionMerger`: the same concept from several sources is one suggestion with every reason (the stronger source's
first) and a combined score, 1 − ∏(1 − s). A new name (no concept id) is one however written (case and spaces) and
joins a concept of the same name. Concepts on the post, dismissed ones, and invalid answers (no id and no name, a
score out of range) are left out. At most 12, best first.

## Kept per version, dismissed per post

Answers are kept in `suggestions` (tenant, post, culture, reader's language): the version, every source's answer as
JSON, and when. A read for the same version uses them; a new version asks the sources again. "Suggest with AI" asks
again and keeps the AI's answers with the cheap ones, for that version.

`suggestion_dismissals` (tenant, post, key): a concept id, or `name:` and the lower-case name for a new name. A
dismissed suggestion is left out on that post, and the rule below no longer names it. Restoring removes the row.

Reading needs the right to read the post; asking AI, dismissing and restoring need the right to edit it
(`actions.editValues` or `actions.translate` on Content's post, else 403).

## The rule "a strong match left out"

`strong-match-missing` (Warning in the starter policy): a concept of the tenant the page names in the headline, or at
least `minTimes` (3) times in the body, that the post does not carry and that is not dismissed on it. At most 5
findings, each with the words as written, the count (`measure`: body, 3, times), and the value it would go in
(`where.property`). It needs Keywords' list: when Keywords does not answer, the check says so in its notes and
finds nothing. Off, it reads nothing.

## The panel

The SEO panel loads the suggestions after each check and lists them under "Suggested keywords", grouped by the value
they go in, with their reasons and score. **Add** puts the concept in that value and saves the post (as the panel's
other changes do: the original language, nothing unsaved); **Dismiss** hides it on this post. New names show without
Add until Keywords can create a concept (7c, 8a).

## Link suggestions

`GET /api/seo/links/suggest?postId=&text=&concepts=&culture=&limit=` ("Link to…" in the editor): published posts to
link to from the selected words or the post's concepts. **Cornerstones first**, then by shared concepts plus twice a
title match (the words in the post's headline, matched as above), then the newest. The post itself and posts it
already links to are left out. Each has its path and title in the language asked, and its reasons ("Cornerstone",
"Shares 2 concepts", "Its headline has these words").

## The orphan report

`GET /api/seo/reports/orphans?page=&pageSize=&culture=` (`seo.reports`): published posts no other post links to,
newest first, with the total; each with up to 3 posts that could link there (the ones sharing most concepts).

## API

| Route | Who | |
| --- | --- | --- |
| `GET /api/seo/suggestions/{postId}?culture=` | the right to read the post | the merged suggestions, the values, the dismissed, each source's state |
| `POST /api/seo/suggestions/{postId}/ai?culture=` | the right to edit it | ask the on-request sources too |
| `POST /api/seo/suggestions/{postId}/dismiss` | the right to edit it | body `{ "conceptId": "…" }` or `{ "name": "…" }` |
| `DELETE /api/seo/suggestions/{postId}/dismiss?conceptId=&name=` | the right to edit it | restore |
| `GET /api/seo/links/suggest` | members | link suggestions |
| `GET /api/seo/reports/orphans` | `seo.reports` | the orphan report |

## What other repos wire

- **DynamicFields (8a)**: the "Suggested" chips in the Keyword picker read `GET /api/seo/suggestions/{postId}` and
  show `Suggestions` whose `Value` is the picker's value key; dismiss through the same API.
- **Module.Ai (8b)**: an `IKeywordSuggester` with key `ai`, declared as a `keyword-suggester` provider, on request
  only; it checks `ai.use` itself (the route checks the right to edit the post). New names it gives are suggested
  with `ConceptId` null.
- **Keywords (optional)**: a bulk list of concepts with all their labels; the text match pages
  `api/keywords/concepts` and keeps the first 2000 concepts for 10 minutes per tenant.
- **Content / ContentDesigner**: "Link to…" in the body editor calls `GET /api/seo/links/suggest`.

## Left as built

- Suggestions are made when read (per post version), not on save.
- AI answers are kept for that version only.
- The text match keeps the tenant's first 2000 concepts.
- The orphan report reads the "could link here" posts per orphan (N + 1 queries on a page of at most 50).
- The design's warning for a post that names a cornerstone's concept without linking to it is not built.
- `ai.use` is left to the AI source; the route checks only the right to edit.
