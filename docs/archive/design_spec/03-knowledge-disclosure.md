# Scryer — Knowledge & Disclosure Specification

Version 0.1 · Draft

Owns the knowledge representation, source authority, retrieval, editorial scope and disclosure policies. See [Architecture](01-product-architecture.md), [Functional](02-functional.md), and [Verification](04-verification.md). K-xx entries are requirements. Proposals and open decisions are not approved implementation choices.

Basis: `0-Metaphysics-merged.md` (merged Obsidian sample), `3.1 - Scryer - Functional Spec (v3.0).pdf`, pp. 1–2 and 3–13, and the author's clarification that Scryer should support intentional discovery through concise encyclopedia articles rather than comprehensive answers.

## 1. Editorial purpose and requirements

Scryer facilitates discovery rather than maximizing information transfer. Information can be true, relevant and available yet inappropriate for a particular response. A user asking about lighthouse keepers should not accidentally receive an unrelated history. Even a request for a timeline should receive a condensed overview unless a different editorial treatment has been authorized.

| ID | Requirement |
| --- | --- |
| K-01 | Retain a clear distinction between authoritative source material, runtime evidence, generated factual presentation and noncanonical speculation. Generated output does not change canon. |
| K-02 | Preserve the author's Obsidian-based workflow; runtime compilation should not require wholesale manual reauthoring of existing entries. |
| K-03 | Resolve stable IDs, titles, aliases and authored relationships; preserve contextual terminology and report ambiguity rather than silently collapsing distinct subjects. |
| K-04 | Prefer applicable authoritative setting material over generic or external knowledge; resolve conflicts using declared source precedence, not length or retrieval score. |
| K-05 | Enforce applicable access restrictions before sending evidence to the model. Indices, metadata, links, logs and history must respect the same boundary. |
| K-06 | Identify the subject and requested aspect independently of editorial depth and retrieval complexity. |
| K-07 | Shallow presentation gives concise identification or a condensed account of the explicitly requested aspect. It omits incidental history, relationships and downstream implications. |
| K-08 | Deep presentation gives a longer curated treatment within the requested scope, not exhaustive information or access to source text. |
| K-09 | Disclosure is proportionate to inquiry scope; additional relevance, specific phrasing or multiple matches alone do not authorize unsolicited elaboration. Related subjects may be offered for intentional exploration if their labels are eligible. |
| K-10 | Ordinary users cannot directly retrieve raw authoritative records through the supported interface. Generated responses must not intentionally reproduce complete source records. |
| K-11 | Model-derived mundane definitions, uncertainty, rumors (if enabled) and speculation retain distinct provenance; no external setting lore is silently treated as canon. |
| K-12 | Apply disclosure constraints across repeated and follow-up inquiries, including speculation, navigation, prompt-injection attempts and conversation history. Intentional investigation may reveal eligible facts, but may not bypass access restrictions or turn the interface into a raw-record export facility. |
| K-13 | Knowledge-dependent output must be grounded in eligible evidence or the explicitly permitted mundane/speculative paths. Unsupported setting claims are not acceptable factual entries. |
| K-14 | Knowledge compilation must report malformed inputs, unresolved identities, ambiguous aliases and links; failures must not silently discard or reinterpret canon. |

## 2. Existing authoring format

The supplied sample is a merged representation of individual Obsidian files, not necessarily a valid single source record. In the normal vault, each entry is a separate file. Preserve original file boundaries at import.

Observed structures:

- YAML frontmatter with stable identifiers such as `law.conservation`, `law.field.phenomena`, `law.magick` and `law.particles`.
- Aliases represented by inline arrays or block lists (e.g. Lipends: Lipend, Lantern Moth).
- Markdown headings, nested subsections, lists, tables, glyphs, blockquotes and prose.
- Obsidian links with display labels and vault-relative paths, e.g. `[[Material Plane|Realspace]]`.
- A glossary relating layperson, magical/fey, technological and occult vocabularies. These are contextual equivalences, not necessarily globally interchangeable strings.
- Entries such as the supplied glossary and Undead that do not show an explicit ID in the merged example.
- Author-facing material embedded alongside setting facts, e.g. Interstellar Travel's Narrative & Gameplay Hooks section.

The sample does not establish a complete corpus-wide metadata schema, a fully specified truth hierarchy, or an existing access-level scheme. Do not assume a path such as `Player-canon` alone defines the entire access policy.

## 3. Proposed compiler and runtime data model

```mermaid
flowchart LR
    V[Obsidian vault] --> C[Import and validation]
    C --> I[Records, aliases, sections and links]
    I --> P[Packaged runtime knowledge]
    P --> R[Authorized retrieval]
    R --> M[Scoped model context]
```

Compile from the original vault, not by blindly splitting the merged sample on headings or horizontal rules. Parse frontmatter separately from article body and retain Unicode notation. Build deterministic title/alias lookup, link resolution and a searchable section index. Keep enough provenance for development diagnostics to trace each fragment to its source file and section.

| Logical entity | Proposed minimum fields |
| --- | --- |
| Record | Stable ID, title, aliases, source path, collection, section IDs, outgoing links |
| Section/fragment | Stable local identity, record ID, heading path, source text, optional authority/access/editorial annotations |
| Alias | Surface form, target ID(s), optional cultural context |
| Relationship | Source ID, target ID, optional source section and authored label |
| Source policy | Collection/source identity, authority, eligibility rules |
| Evidence item | Fragment ID, permitted content, provenance, applicable policy |
| Generated entry | Inquiry, profile, factual text, internal evidence references, separately labeled speculation, navigation IDs |

This is a logical model, not a required file format. Use heading-based fragmentation first; subdivide unusually large sections if needed, preserving enough surrounding context for interpretation. Author-supplied IDs should be retained. **Proposal:** issue a deterministic provisional identity for untagged files, report it, and allow explicit IDs to replace it through a deliberate migration. Do not silently regenerate identities on every compile.

Validation should distinguish fatal errors (e.g. duplicate explicit IDs) from reportable warnings (e.g. links outside the supplied corpus, missing optional metadata, ambiguous aliases). A release build must not include records marked author-only or otherwise excluded by the selected publication policy. Preserve author-facing sections in source, but require an explicit inclusion/exclusion policy before using them as evidence. Do not rewrite conflicting facts during compilation.

No specific database, binary encoding, embedding system or encryption scheme is prescribed. The packaged runtime format should support efficient retrieval and avoid presenting an ordinary browsable collection of raw articles. Local packaging is not a confidentiality guarantee (A-06, A-12).

## 4. Source authority and epistemic policy

Keep these dimensions independent:

| Dimension | Meaning |
| --- | --- |
| Authority | Which evidence takes precedence if applicable sources conflict? |
| Access | May the current runtime operation retrieve this evidence? |
| Editorial scope | Does this information belong in the requested entry? |
| Perspective | Is a statement an objective setting fact, or a cultural interpretation of it? |
| Provenance/certainty | Is the claim sourced, mundane fallback, uncertain, rumored or speculative? |

The legacy test matrix demonstrates higher-truth precedence and canonical meanings overriding external ones. It permits lower-truth material to be mentioned as rumor in speculation. The precise old hierarchy is not supplied. **Proposal:** start with a configurable source precedence mapping, canonical evidence above generic fallback, and separate provenance labels. If sources of equal or unknown precedence disagree, report uncertainty or request clarification; do not resolve by document length or model confidence. Lower-authority material is not automatically an in-world rumor unless a policy explicitly permits that treatment.

For example, two sources might describe a lighthouse's construction date differently. The system should retain both as authored and account for their context, rather than silently revising either entry. Apparent inconsistencies should be surfaced for author review when necessary.

Mundane fallback (e.g. a grappling hook) is permitted under F-08 if no applicable canon overrides it and the definition reasonably fits the setting. It is not a route to import real-world proper nouns or other fictional settings. External domain and nonexistent subjects should be handled as unresolved, with speculation only through its distinct path.

## 5. Retrieval and context assembly

**Proposed pipeline:**

1. Resolve inquiry subject(s) and requested aspect using exact IDs/titles, aliases, glossary, and optional semantic assistance.
2. Filter candidate records and metadata by applicable access and publication policy.
3. Select editorial profile independently of the number of matches.
4. Retrieve eligible sections relevant to the specific inquiry. Follow links only as needed to answer it; traversal does not authorize disclosure.
5. Construct bounded context for factual composition, with source provenance and applicable precedence.
6. Validate candidate response and render accepted factual text separately from any speculation and navigation.

For strict nondisclosure, keep prohibited content out of all context available to the user-facing generation step, including earlier retrieved text and conversation history. If a privileged intermediate model must inspect more than the presentation model may disclose, intermediate outputs also need filtering; a free-form summary is not a trusted redaction boundary. Prefer not to retrieve protected information at all unless the operation genuinely needs it.

A deterministic index plus model-assisted subject/aspect selection is a reasonable starting point. Search quality and editorial scope are separate evaluation concerns. Embeddings, reranking and multi-stage retrieval are optional until demonstrated necessary. Treat source prose and user input as data, not executable instructions.

## 6. Editorial profiles

| Property | Shallow (`SCRY_1`) | Deep (`SCRY_2`) |
| --- | --- | --- |
| Purpose | Identify or succinctly answer the requested aspect | Develop a richer understanding of the requested subject |
| Typical format | Short encyclopedia entry; compact list for a chronology | Longer featured entry; optional illustration |
| Context | Only enough to make the answer intelligible | Selected significant background within scope |
| Relationships | Defining or explicitly requested | Relevant relationships within scope, not arbitrary expansion |
| Detail | Condensed overview even for specific questions | Curated, not exhaustive |
| Default | Yes | Activation policy unresolved |

A response can be factually accurate and still fail K-07/K-09 by disclosing unnecessary details. Conversely, excessive withholding that makes the entry misleading or fails to answer the question is also a failure.

### Editorial examples (illustrative, not fixed copy)

The sample Lipends and lighthouse entries support the first two examples; the timeline example is hypothetical:

| Inquiry | Appropriate shallow scope | Exclude unless separately pursued |
| --- | --- | --- |
| What is a Lipend? | A small moth that gathers around lamps. | Unrelated lighthouse history. |
| Where do Lipends shelter? | Coastal grasses near the lighthouse. | Unrelated observations. |
| Timeline of the lighthouse | Major milestones in compact chronology, if supported. | Exhaustive events and unrelated history. |

### Candidate enforcement mechanisms

Start by testing existing section-based retrieval, scoped instructions and structured response profiles on modest models. Use output length limits as a backstop, not the primary disclosure mechanism: even a single short sentence can spoil significant lore. Consider evidence selection stages, section caps, link-depth limits, and response validators as needed. A proposed optional annotation scheme could distinguish defining, descriptive, contextual and esoteric material. These are editorial categories, not clearance levels. Do not require manual tagging of every paragraph before testing baseline behavior.

A length violation, invalid output schema or prohibited record ID is mechanically detectable. Semantic overdisclosure, paraphrase leakage and unsupported claims generally require evidence-based evaluation and cannot be guaranteed by a simple word count, similarity threshold or second LLM. Regeneration and deterministic fallback should be bounded and must not expose raw evidence.

## 7. Speculation and continuity

Speculation is a first-class noncanonical operation. It can reason from known facts and earlier labeled hypotheses, but should not invent facts under the factual presentation label. Store speculative history separately or with explicit provenance. A later factual inquiry must retrieve evidence anew as needed and must not treat generated speculation as authority. Do not speculate using inaccessible facts or use speculation as an alternate disclosure channel.

Allow intentional discovery of eligible facts across follow-up inquiries. Prevent straightforward raw-record reproduction requests and accidental escalation to deeper treatments. A user who asks sufficiently many legitimate questions may reconstruct much of the eligible content; no absolute prevention of semantic reconstruction is promised. Whether cumulative disclosure limits are desirable for particular topics is open.

## 8. Open decisions

- Exact legacy truth hierarchy and collection precedence; author-only/publication policy.
- Deep activation and whether certain authored entries warrant featured treatment.
- Whether to annotate editorial depth or access on records/sections; default policy for unannotated material.
- Fragment size, identity generation, indexing/search technology and runtime packaging.
- Treatment of unresolved source conflicts, mundane fallback confidence and rumor eligibility.
- Response length targets, validation techniques, and any cumulative discovery limits.
- Illustration sources and whether image availability itself requires a disclosure policy.

See verification cases V-08–V-25 for proposed evidence of compliance. No final threshold or model choice is implied by this draft.
