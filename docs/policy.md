# The SEO policy and the publication profile (as built)

Wave 2c of [the rollout](rollout.md): the tenant's **SEO policy** and its **publication profile**, their API, data
and screens. The checks that use them come in wave 3a, the editors' SEO panel in wave 4a. The design is in
[design.md](design.md), [page-rules.md](page-rules.md) ("Starter policy") and [site-and-crawl.md](site-and-crawl.md)
("The publication profile"); this page says what was built and where.

## Contents

- [The policy](#the-policy)
- [Rules, levels and limits](#rules-levels-and-limits)
- [The starter policy](#the-starter-policy)
- [Resolving a rule for a post](#resolving-a-rule-for-a-post)
- [The publication profile](#the-publication-profile)
- [Keyword links](#keyword-links)
- [Versions](#versions)
- [API](#api)
- [Event](#event)
- [Data](#data)
- [Screens](#screens)
- [For the next waves](#for-the-next-waves)

## The policy

One per tenant (`SeoPolicy`, Core/PolicyAggregate). Its document (`PolicyDocument`) has two parts:

- **rules**: for each rule, a level, its limits, and overrides per post kind, language, or both;
- **profiles**: the publication profile per language.

When the module is activated for a tenant, it saves the **starter policy** as **version 1**, saved by `seo:starter`
(the module, shown as "the SEO module") with the comment "The starter policy", and announces it like any save. A
tenant's initializer does it (`StarterPolicyInitializer`, Infrastructure), after the migrations, for every active tenant
when the module loads and for a tenant when it is added or re-activated; a tenant that has a policy is left alone, and
when two replicas seed the same tenant at once the first one's version 1 stands. Should a tenant still have no policy,
the starter policy is read as version 0 without being saved (`isStarter`), and the first save makes version 1.

## Rules, levels and limits

A rule has a key (`lead-image-alt`, `description-length`), a group, an English title and description (the keys of the
Arabic translations), a starter level, its limits, and what it reads from the post. The built-in rules are in
`RuleCatalog` (Core); the server serves the catalog at `GET /api/seo/rules` through `IRuleCatalog`, so a later module
can add rules.

| Level | JSON | What it does |
| --- | --- | --- |
| Off | `off` | Nothing |
| Warning | `warning` | The editor sees it, and may publish |
| Blocks | `blocks` | Publishing stops until it is fixed, or the desk overrides it (`content.publish-override`) |

The words are those of the platform's `PublishCheckLevel`, plus `off`. They are read in any case: the generated
.NET client writes `Off`, `Warning`, `Blocks`.

A limit is a whole number from 0 to 100 000 (`minChars`, `maxPixels`, `words`, ...); a limit the policy does not set
takes the rule's starter value. A rule that no installed module provides is kept in the policy, with any limits, and
shown as unavailable; it is never run.

An override names a post kind (`post.news`), a language (`ar`), or both, and changes the level, some limits, or both.

## The starter policy

`StarterPolicy` (Core), from page-rules.md:

- **Blocks**: a missing lead image alternative text (`lead-image-alt`, which reads the post's `imageAlt` value from
  DynamicFields), a missing alternative text on a body image (`image-alt`), a lead image under 696 pixels wide
  (`lead-image-min-width`), a missing headline (`headline-required`), a missing description (`description-required`).
- **Warning**: every other rule.
- **Thin content** (`body-min-words`, 300 words) has starter overrides per kind: news 150, article 300, review 400,
  photo story, video and story 0. Other kinds (blog, reportage, other) take the rule's 300.
- The profile is empty.

Starter limits: title width 580 px, news headline 110 characters, description 50 to 160 characters and 920 px, image
alternative text at most 125 characters, lead image 1200 px wide (warning), slug 75 characters, a subheading every
300 words, paragraphs of at most 150 words, at least one internal link, one external link per 100 words, the strong
match three times.

## Resolving a rule for a post

`PolicyResolver` (Core) gives each rule's level and limits for a post kind and a language. Most specific first: an
override for the kind and the language, then one for the kind, then one for the language, then the rule. Each value
(the level, each limit) comes from the most specific place that sets it, so an Arabic override can change a limit
while a news override changes the level.

A rule the catalog has and the policy does not name (added after the policy was saved) takes its starter setting;
the policy page shows it as new until the next save.

## The publication profile

Per language (`PublicationProfile`): name, alternate name, logo and AMP logo (a Storage asset or an address, with its
size), the home page's description (phase 3), the profiles elsewhere (`sameAs`, at most 20 http(s) addresses), the
language's own host (`primaryHost`, `ar.example.com`; phase 3: optional, the publication's primary host otherwise), the
trust pages by schema.org property (`publishingPrinciples`, `correctionsPolicy`, `ethicsPolicy`, `masthead`,
`ownershipFundingInfo`, `actionableFeedbackPolicy`, `verificationFactCheckingPolicy`, `unnamedSourcesPolicy`; an
address or a path on the site), the X handle (stored with its `@`) and the Google News name.

The profile is part of the policy document, so it is versioned with the rules and a check names one version for both.
Phase 3 adds the publication's AMP setting and primary host (`publication`) and the site settings (`site`): see
[site.md](site.md).

## Keyword links

Wave 5d. The document's `linking` section (`LinkingSettings`, Core) says how `Seo.Linking` links a post's concepts in
its body ([linking.md](linking.md)):

| Setting | JSON | Starter | What |
| --- | --- | --- | --- |
| On | `enabled` | yes | Off: no keyword links on any post (a post can also turn them off for itself, `keywordLinks`) |
| Links per post | `maxLinks` | 10 | 0 to 100; the post's own links count first |
| `rel` | `rel` | `nofollow` | On links to a concept's page elsewhere (`sameAs`); words from `nofollow noopener noreferrer sponsored ugc external`, or none |
| Tag pages | `tagPrefix` | `/tags` | The tag pages' path (`/tags`: `/{language}/tags/{slug}` on the site); none: concepts link to their first `sameAs`. Edited on the Site page (phase 3, [site.md](site.md)) |

They are the same for every post kind and language. Validation writes `rel` in lower case, each word once, and the
tag prefix as a path with a leading `/` and no trailing one; it refuses the site's root, queries, fragments and
spaces.

A version saved before them has no `linking` section and reads with the starter settings (`EffectiveLinking`;
`GET /policy` says `linkingIsNew`). A save without `linking` (the profile page, an older client) keeps the current
version's. On the module's next activation, a policy without them gets the starter settings once, as its next version
saved by `seo:starter` with the comment "The keyword link settings" (`LinkingPolicyUpgrader`, after
`StarterPolicyUpgrader`); everything else in the policy is kept, and a policy that already has them is left alone.

## Versions

Each save is the next version, kept forever (`policy_versions`), with who saved it (a user id; the pages show the
name through the host's `IUserNameService`, "you" for the signed-in user), when, and an optional comment
(at most 500 characters). A save names the version it was based on; when another save came first, it is refused
(409) instead of undoing that change. The policy's `Version` is a concurrency token too, so two saves racing on the
same version cannot both win. Restoring an old version saves it again as the next version.

Before saving, `PolicyValidation` checks the whole document and reports every problem (400): rule keys, limits the
rule does not take, values out of range, overrides that name nothing or change nothing, duplicates, languages,
addresses, host, X handle. It writes the document one way: keys and languages in lower case, text trimmed, empty
parts left out.

## API

Under `/api/seo`, for a signed-in member of the tenant.

| Method and route | Permission | What it does |
| --- | --- | --- |
| `GET /policy` | any member | The current policy, with every catalog rule, `newRules`, `unavailableRules`, `linking`, `linkingIsNew`, `site`, `publication`, `siteIsNew` and the shipped `crawlers` |
| `PUT /policy` `{ basedOn, rules, profiles, linking, site, publication, comment }` | `seo.policy` | Save the next version (without `linking`, `site` or `publication`, the current version's are kept); 400 with every problem, 409 when `basedOn` is not the current version |
| `GET /policy/starter` | any member | The starter policy as it is today |
| `GET /policy/resolve?postKind=&language=` | any member | Each rule's level and limits for that kind and language, the profile in that language, the keyword link settings (`linking`) and the site's host (`siteHost`, below) |
| `GET /policy/versions?page=&pageSize=` | any member | The saved versions, newest first (who, when, comment) |
| `GET /policy/versions/{version}` | any member | One saved version (1: the starter policy the module saved) |
| `GET /rules` | any member | The rule catalog |

`Seo:MaxPageSize` (default 100) caps the page size of the versions.

`siteHost` is the host readers reach the site on, for the panel's search preview: the language's own host, else the
publication's primary host (phase 3), else the first other language's (by language), else the tenant's first host name
(the names the platform resolves the tenant by), in lower case; null when none is known.

## Event

Each save publishes `seo.policy-changed.v1` (subject `policy`) through the module's outbox, in the same save:
`{ version, changedBy, at, languages }`, the languages being those with a profile. Wave 3a can use it to recheck or to
drop cached policies.

## Data

Schema `seo`, tenant database:

- `policies`: one row per tenant (unique `TenantId`), the current `Version` (concurrency token) and `Document` (JSON);
- `policy_versions`: one row per saved version (unique `TenantId`, `Number`), its `Document`, `SavedBy`, `SavedAt`,
  `Comment`;
- `integration_outbox`, `integration_inbox`: the platform's.

Migrations for PostgreSQL, SQL Server, MySQL and Oracle (`Data/Migrations/<Provider>`). On Oracle the documents and
the outbox envelope are `NCLOB`, since a policy with Arabic profiles passes 2000 characters.

## Screens

The **SEO** menu group, for holders of `seo.policy`:

- **SEO policy** (`/seo/policy`): the rules by group, each with its level, limits (an empty box is the rule's default)
  and overrides per post kind and language; a preview of the rules for a kind and language (`resolve`); the history,
  where a version can be opened and restored; save with a comment, discard, or start again from the starter policy.
  **Keyword links**: on or off, links per post and the `rel` of links to other sites (the tag pages' path is on the
  Site page).
  The post kinds come from DynamicFields (`GET /api/dynamicfields/catalog/root-post-fields`), or the starter kinds.
- **Publication profile** (`/seo/profile`): one tab per language, a language can be added; the logos are picked from
  Storage's public images. Saving keeps the rules as they are.

A member without `seo.policy` who opens either page sees it read-only. Arabic texts are in `src/Module.Seo/i18n/ar.json`;
the stylesheet uses logical sides and theme colours only.

## For the next waves

- **3a (checks)**: built; see [checks.md](checks.md). The checks read the policy through `PolicyReader.CurrentAsync`
  and `PolicyResolver.Resolve` and name its version in each result. The starter policy now sets Arabic description
  limits (60–200 characters). A policy seeded before 3a gets them once, on the module's next activation, as its next
  version saved by `seo:starter` (`StarterPolicyUpgrader`): Arabic limits the tenant already set are kept, only the
  missing ones are added, and a tenant who removes them afterwards is not upgraded again.
- **4a (SEO panel)**: `GET /policy/resolve?postKind=&language=` gives the panel what applies to the post being edited.
- **5d (keyword links)**: built; the `linking` section above, and the library in [linking.md](linking.md).
- **9c (the site)**: built; the `site` and `publication` sections, manual redirects and the public answers at
  `/api/seo/site/…`, in [site.md](site.md).
- **10b (sitemaps and feeds)**: built; `site.sitemapLeaveOut` (address prefixes left out of the sitemaps), the
  sitemaps, the feeds and `llms.txt` in [site.md](site.md).
- Other parts of the policy in the design (a news sitemap and image entries on or off, IndexNow, title templates, which concepts are linked) are not in
  the document yet; unknown parts are ignored on read, so adding them later keeps old versions
  readable.
