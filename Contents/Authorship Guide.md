---
id: meta.authorship-guide
hidden: true
primary_audience: [scryer-designer, scryer-author]
---
# Authorship Guide

This guide records Orr's authorship standards and can grow as new standards are established.

## Required metadata: unique article IDs

Every article must have an `id` in its YAML frontmatter, unique across the vault. This is is vital for scryer to catalog and graph information. Before assigning an ID to a new article, search the vault to make sure it is not already in use.

```yaml
---
id: law.example
---
```

Existing IDs often use categories such as `law.*`, `faction.*`, `place.*`, or `plane.*`. These are conventions, not requirements; uniqueness is the rule.

Apply this rule to new articles. Older articles without IDs do not need to be retroactively updated as part of adopting this guide.

## Other important metadata

- `hidden: true` - scryer excludes these articles during compile. Use this label for author-facing material and definitive truths unavailable to in-world sources separately from accessible knowledge; often consolidates a discovery pathway into one place. Also useful for non-canonical or drafted details. 
- `scryer_kind: record` - scryer uses this label to distinguish records from knowledge. Knowledge describes true statements from an omniscient or semi-omniscient perspective; records are diegetic writings with a point of view. See below for more guidelines on records.
- `year start` and `year end` - scryer will eventually use these to differentiate chronological events. Keep the article focused on the event within that interval. Background and aftermath can explain it, but should not silently inherit dates that misrepresent them.
- `apocrypha_allowed: true` - permits the experimental editorial workflow to
  consider the article for apocrypha. Only a YAML boolean true qualifies;
  false, missing, and invalid values do not. Permission applies to the entire
  article, with no section or directory inheritance. It is not a secrecy or
  access-control mechanism; the older apocrypha command uses different rules.

The compiler can assign a provisional path ID to knowledge without an authored
ID, but relationship endpoints and sources require uniquely matching authored
IDs. Record files require nonblank `id`, `name`, `type`, and `sender`, and
record ID collisions stop compilation. Keys implying encryption or locking
cause a record to be omitted; records are currently plaintext. For exact
technical behavior and warnings, see [compilation and metadata](../docs/compilation.md).
## Search-friendly metadata: titles, aliases, and section names

These are weighted strongly for searching and evidence selection; they should accurately describe the information contained within.

- Use a descriptive filename for the article's subject. The compiler uses the filename as the search title.
- Use `aliases` for authored alternative names for the **same article subject**. Do not list a constituent place, a related person, or a broader concept as an alias; describe related subjects in prose.
- Before adding an alias, check whether another article uses the same name. Shared or ambiguous names can be legitimate; preserve them when the lore warrants it, and explain the distinction in prose rather than forcing artificial uniqueness.
- Use descriptive subheadings for distinct topics, and provide enough context in each substantive section to understand its subject without relying solely on a parent heading. Prefer natural wording over keyword stuffing.
- A parent heading followed immediately by subsections is fine; do not add filler solely to give it text. Search and compilation should handle such headings without mistaking them for substantive evidence.

### What should constitute one article?
One article should offer a coherent account of a recognizable subject—not merely collect facts sharing a type, and not exist solely to provide a graph node.

Split when…
- The subject has an independent identity people will ask about.
- It participates in meaningful relationships independently of its surrounding subject.
- Its account is substantial enough to stand alone.
- Separation preserves a genuinely different source or perspective.
- Keeping it together makes the parent unwieldy.
- Metadata labels apply to one section, but not another.

Consolidate when…
- One article is primarily an aspect of the parent subject.
- One article needs another's context to make sense.
- Separation produces repetitive orientation and constant cross-reference.
- Multiple stub articles describe different aspects of the same thing.

Types such as location, event and culture are useful distinctions to make, but they should not necessarily force file boundaries.

## Discoverability: provisional spacer audiences

`discoverability` is an article-level search-ranking adjustment, separate from
salience. Omit it for ordinary public information (currently neutral at 3);
use 1–2 for less accessible information and 4–5 for information especially
widely taught, promoted, or needed by spacers. Use `discoverability: "?"` when
the lore does not support a confident judgment. The quoted question mark is
valid YAML, but currently produces a compiler warning and ranks neutrally.
These weights do not prevent retrieval or guarantee secrecy.

As a provisional model for the **spacefaring** population, sages are a huge
population and the default spacefarers; academics are large; the working
class and Githyanki are big; theologians and clerics are small; and elementals
and Trust insiders are tiny. These audiences overlap and do not account for
every sentient being in Orr. Their relative sizes are not precise figures, and
the size of a group alone does not establish the secrecy or circulation of any
particular fact.

Knowledge of the Astral Plane and space travel is common. The Cosmic Taffy
Pull is scientific or academic knowledge, analogous to the Big Bang, rather
than primarily cultural history. Well-documented cultural histories, such as
those of Fornax's elementals, the Githyanki, or the Coalition, are less widely
known but not obscure. Subspace, the afterlives, and theology are uncommon or
specialized. These are starting points: a broad summary can circulate more
widely than specialist details, and a single article may contain both.

## Diegetic records

Records are documents available through Scryer, not a complete archive of everything written in Orr. Give each record a plausible reason to be available on the Aethernet: consider who created it, who preserved or published it, and why it is accessible. A private document, for example, might survive in a recovered shipwreck collection; do not assume that all private documents are public. 

### Semantic relationships
Records can be linked to other records or to knowledge files. At minimum, connect a record to the entity or organization that currently holds the record. Most records can be connected to one of these:
- **Salvage archives:** material recovered from derelicts, wrecks, and space junk, such as journals, ship logs, manifests, cargo documents, and research notes.
- **Academic journals:** published research and associated material in fields such as magic, science, and theology.
- **Media archives:** news, interviews, advertisements, blogs, and other published media.
- **Faction archives:** material made available by or about particular factions; consider why an internal document has become accessible. Githyanki have a vested interest in illithids documents; the Trust has business records and marketing material; the Coalition of Sages would have academic research and cultural relations/agreements.

Choose a format that suits the document's purpose. Ledgers and manifests can use CSV-like rows; audio and video can be represented as transcripts, with useful descriptions of nonverbal content where appropriate. Journals, correspondence, articles, and logs can retain their own forms.

Write documents to serve their in-world purposes, not solely to deliver clues. Include ordinary details that make sense for the author and context, and include some records that enrich the setting without advancing a particular discovery. A record is a potentially fallible source, not an automatically definitive account.
## Discovery pathways

The Trust and dragon-sickness investigation is a model for authoring
discoveries, not a fixed recipe or proof that every pathway works. Develop each
pathway from the questions a reader might ask:

- **Separate context from conclusions.** Ordinary knowledge can explain
  relevant places, institutions, and phenomena without assembling a concealed
  connection. Preserve definitive author-only canon separately from what
  accessible sources establish.
- **Distribute evidence by provenance.** Records should offer different,
  limited perspectives rather than repeat a complete explanation. Consider
  what each creator could observe, what they inferred, and what they could
  not know. Contradictory or mistaken sources should be intentional, not
  silently reconciled.
- **Make the inference possible, not compulsory.** Give readers meaningful
  points of comparison across records and knowledge, but distinguish a
  plausible explanation from one the available evidence proves. Decide
  whether a pathway is meant to support a hypothesis or establish a conclusion,
  and author enough evidence for that intended level of confidence.
- **Build a world around the clues.** Documents should have ordinary purposes
  and details, and some records should reward reading without advancing the
  central mystery. Use the source and format conventions above; do not make
  irrelevant material merely filler or ensure every detail hides another clue.
- **Review the whole accessible trail.** Titles, metadata, to-do notes,
  knowledge articles, records, and relationship edges can disclose a
  connection independently of the intended evidence. A plausible reason for
  a record to be archived and accessible is part of its provenance.
- **Try the pathway in Scryer.** Ask a natural question before and after
  opening records; try searching for and reading the documents, then
  speculating. Check whether answers understand the question, distinguish
  observation from inference, and use the relevant evidence. Treat a
  successful session as an example, not a guarantee across queries or models.

Current compilation excludes files marked with a valid `hidden: true` before
indexing and graph construction. Rebuild and review old packages separately.
Included text and diagnostics can still mention hidden material, and graph
metadata can reveal connections. Records are plaintext in the package, even
before being opened in a session. Neither labels nor document structure provide
secrecy or access control; see [compilation and metadata](../docs/compilation.md).

## Semantic relationship pilots

Relationship sidecars are navigation aids, not independent evidence. Each edge should lead a newcomer toward a useful existing article, with source articles and exact headings supporting the assertion. Reading an endpoint does not automatically read the sources: put enough context and links in a stub to help the next step. Do not create a node for every role mentioned in prose, or treat a descriptive group as a formal organization.

### Sidecar format and checks

Save edges in a `*.relationships.yaml` file. Subject, object and source
articles use uniquely matching authored IDs, not filenames or provisional
path IDs; matching is case-insensitive. Predicates use lowercase snake_case.
The compiler checks their shape, not whether they fit the setting.

`sources` is required but can technically be empty; the sourcing guidance
above is an editorial standard, not a compiler guarantee. Optional source
headings must match exactly one heading, including case and punctuation.
Review compilation warnings: invalid entries are omitted and invalid sidecar
files are rejected. Hidden IDs can block references. Recompile after edits.
See [sidecar format and inspection](../docs/compilation.md#links-and-relationships)
for a generic example and technical details. Inspection is not proof of a
claim, successful discovery or confidentiality.

### Predicate conventions

Prefer a small, reusable vocabulary with a consistent subject and object, rather than encoding a whole sentence in a predicate. In the Oorc pilot:

- `cultural_presence_on`: people or cultural group → place where some members live or participate in local culture; it does not mean all members live there, that they are native, or that they govern it.
- `stewardship_of`: people or group → place they maintain or tend; it does not imply sovereignty or direct rule.
- `protects`: people or group → entity or place they protect; it does not imply ownership or worship.
- `located_in`: entity → containing place, as in the existing spatial pilot.
- `part_of`: constituent → larger whole, including a people or cultural group → the broader people of which it is a part; this does not imply a centralized organization.
- `operates`: people or group → organization or facility operated by some of its members; it does not imply that every member participates or that the organization represents the whole people.
- `aligned_with`: group → group with which it is aligned; the edge alone does not establish membership, public acknowledgment, or the terms of the alignment.
- `participated_in`: person or group → event in which they took part; it does not specify their role, imply that every member participated, or establish an outcome beyond the source.
- `has_interest_in`: person or group → place or entity in which it has a documented interest; it does not imply control, ownership, or presence.
- `built`: person or group → entity it constructed; this does not establish present ownership or operation.

These are provisional authoring conventions, not a compiler-enforced ontology. Reuse a type only when its direction and scope fit the sourced claim, not merely because it sounds close. Prefer people and factions as subjects of cultural and political edges; retain the existing place-subject direction for spatial predicates where appropriate. Avoid redundant inverse edges: navigation can offer relationships from either endpoint. Use a time qualifier when a claim is explicitly historical or time-limited, and do not flatten disputed accounts into a settled edge. Existing pilots may use different predicates and are not automatically migrated by this guidance.
