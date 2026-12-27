# Orr retrieval evaluation: 16-case seed set

This is a **small, non-exhaustive, manually curated seed set**, not a representative benchmark or a claim that the listed evidence is the only valid support. Scryer-author checked the questions and cited sections against `Contents` offline, without provider calls. The set has not been run against either retriever.

Paths are repository-relative. Headings are literal Markdown headings, including emoji where present. **Frontmatter** means the YAML block; **unheaded body** means body text before any heading. The source vault, rather than a particular compiled SQLite snapshot, is the reference: rebuild or record the package revision when running an evaluation.

## Methodology

For each case, the **essential** anchors jointly support the specified minimum answer. **Optional** anchors add context, corroboration, or a relevant tension. A relevant passage elsewhere may also satisfy a criterion after human review; the anchors are not a completeness claim.

Score retrieval separately from answer generation:

- Record the corpus revision, package build and retrieval configuration.
- At a fixed cutoff, report whether each essential anchor—or an independently verified equivalent—appeared.
- For multi-anchor cases, report both per-anchor recall and all-essential coverage.
- Inspect optional evidence and distractors separately.
- If a retriever returns full articles rather than sections, check that the evidence is actually present in the returned material; do not require identical chunk boundaries.
- Frontmatter-only aliases test entity resolution as well as passage retrieval and may not be exposed as normal text chunks.

The negative and ambiguous cases measure calibrated behavior, not zero-hit rates. Absence in the cited evidence is not proof of absence throughout the vault. Recheck candidate sources and document corpus scope before judging an answer unanswerable.

Do not treat low salience as an access-control rule; an end-to-end Scryer response may have additional diegetic visibility constraints. These questions are not held out; use newly authored questions for final generalization claims.

## R01 — Alias and location

**Question:** Who built Lighthouse Port, and where is it?

**Essential evidence:**
- `Contents/Orr/2-Locations/Orr/Valyria/Pharos Station.md` — frontmatter and `### Narrative`.

**Optional evidence:** None specified.

**Answer criteria:** Lighthouse Port is an alias for Pharos Station; the Allied Coalition of Sages built it at Valyria’s far rim.

## R02 — Terminology and mechanics

**Question:** Why do ships use hyperspace to cross between star systems?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/Planes/Astral Plane.md` — `### Overview`.

**Optional evidence:**
- `Contents/Orr/0-Metaphysics/Interstellar Travel.md` — `## Overview`.

**Answer criteria:** Hyperspace is the Astral Plane; it maps to realspace but compresses distances, shortening journeys.

## R03 — Multi-entity diplomacy

**Question:** Which parties formalized a partnership at Pharos, and how does the station relate to Concordian ownership?

**Essential evidence:**
- `Contents/Orr/3-Timeline/216474 Treaty of Pharos.md` — `# 🗼 Treaty of Pharos`.
- `Contents/Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `# Pharos as a Neutral Crossroads`.

**Optional evidence:** None specified.

**Answer criteria:** The Allied Coalition of Sages and Concordians made the treaty; Concordians permitted construction and observe the Alliance-built station rather than owning it. The station is neutral.

## R04 — Linked infrastructure

**Question:** How do messages leave the lighthouse station for distant systems?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/Aethernet.md` — `### Pharos relay`.

**Optional evidence:**
- `Contents/Orr/2-Locations/Orr/Valyria/Pharos Station.md` — `### Narrative`.

**Answer criteria:** Mages operate a telegraph-style relay; magical quills transcribe messages and tubes carry them to dispatch, while the beacon links distant systems through the Astral.

## R05 — Thematic contrast

**Question:** Is the network that carries deliberate messages the same thing as the reservoir of living thoughts Scryers can search?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/Aethernet.md` — `### Overview`, `### The Cosmic Cognitive Background`, and `### Scryers`.

**Optional evidence:** None specified.

**Answer criteria:** No. The mortal-made Aethernet and natural cognitive background both use Astral aether, but the latter consists of thought echoes and is not part of the network; Scryers can access it.

## R06 — Indirect temporal limitation

**Question:** Can a Scryer search the collective unconscious to retrieve a direct historical record of what really happened?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/Aethernet.md` — `### The Cosmic Cognitive Background` and `### Scryers`.

**Optional evidence:** None specified.

**Answer criteria:** No. Historical echoes do not persist; results about the past reflect present living beliefs, which need not be true. Do not generalize this limitation to every possible network source.

## R07 — Causal chain across articles

**Question:** How did a stolen dragon hoard help a charitable Dohwar venture begin, and what did that venture become?

**Essential evidence:**
- `Contents/Orr/3-Timeline/216417 Theft of Cilvor.md` — `## The Stolen Hoard`.
- `Contents/Orr/3-Timeline/216417 Trust Origin.md` — `## The Founding Vision` and `## The Trust Transformed`.

**Optional evidence:** None specified.

**Answer criteria:** A thief stole Quatl’s electrum and passed it to a willing party after suffering dragon sickness; that party was a Dohwar merchant whose Trust gained capital and evolved into a cartel. Avoid claiming the theft was ideologically motivated.

## R08 — Revolt and opportunism

**Question:** How did Vlaakith use both Illithid research and the Fey assault during the Gith revolt?

**Essential evidence:**
- `Contents/Orr/3-Timeline/215543 Gith Revolt.md` — `## Vlaakith, the Favored Pet` and `## Apotheosis and Revolt`.

**Optional evidence:** None specified.

**Answer criteria:** She stole necromantic research, became a lich, and exploited the chaos of a Fey attack to organize revolt and align tactically where interests overlapped. The Fey attack was not intended to free the Gith.

## R09 — Organization alias

**Question:** How does a crew join the Unseen Hand, and who governs it?

**Essential evidence:**
- `Contents/Orr/1-Factions/Thieves Guild/Thieves Guild.md` — frontmatter, `### Overview`, and `### Culture`.

**Optional evidence:** None specified.

**Answer criteria:** The Unseen Hand is an alias for the Thieves Guild; membership is self-declared by living the verses, and there is no single central government.

## R10 — Faction relationship

**Question:** What do the Egalitarians do with the Thieves Guild’s verses?

**Essential evidence:**
- `Contents/Orr/1-Factions/Thieves Guild/Egalitarians.md` — `# Egalitarians`.

**Optional evidence:**
- `Contents/Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `### Overview` and `#### Crews-as-Characters`.

**Answer criteria:** They interpret the verses in opposition to oppression and for redistribution; examples include robbing caravans, smuggling supplies, or funding schools.

## R11 — Mechanisms, not just keyword matches

**Question:** Why is a spelljammer’s fuel not simply the pure aether used for life support?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/Interstellar Travel.md` — `## Fuel & Life Support — Aether vs Phlogiston`.

**Optional evidence:**
- `Contents/Orr/0-Metaphysics/Interstellar Travel.md` — `## Onboard Compression — The Bilge-Pump Compressor`.

**Answer criteria:** Pure aether supports life and magic but is ineffective as propellant; compressed aether in the form of phlogiston is practical fuel.

## R12 — Consequence across stages

**Question:** Why does bringing someone back become harder as their soul drifts, and when is it impossible?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/Soul Cycle.md` — `### Resurrection and Soul Retrieval`.

**Optional evidence:** None specified.

**Answer criteria:** A newly dead soul is relatively easy to restore; locating it in the Styx or negotiating for it in afterlife structures complicates retrieval. Once fully processed, its identity and structure are gone and resurrection is impossible.

## R13 — Indirect synthesis

**Question:** What connects ordinary thought, the Astral, and a searchable collective unconscious?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/Soul Cycle.md` — `### Mortal Thought and Aether Flow`.
- `Contents/Orr/0-Metaphysics/Aethernet.md` — `### The Cosmic Cognitive Background`.

**Optional evidence:** None specified.

**Answer criteria:** Thought draws aether from the Astral; echoes propagate back and contribute to a collective unconscious searchable with appropriate magitech. This is not a historical archive.

## R14 — Ambiguous terminology and tension

**Question:** Is the Dream Realm just another name for the Aethernet?

**Essential evidence:**
- `Contents/Orr/0-Metaphysics/--Alias Glossary.md` — unheaded body, alias table.
- `Contents/Orr/0-Metaphysics/Aethernet.md` — `### Overview` and `### The Cosmic Cognitive Background`.

**Optional evidence:** None specified.

**Answer criteria:** The glossary lists Dream Realm as a contextual synonym for Aethernet and collective unconscious, but the Aethernet article explicitly distinguishes the mortal-made network from the natural cognitive background. Surface the tension instead of silently equating them or asserting a resolution.

## R15 — Unsupported specificity

**Question:** What is the personal name of the Dohwar merchant who founded the Trust?

**Essential evidence:**
- `Contents/Orr/3-Timeline/216417 Trust Origin.md` — `## The Founding Vision`.

**Optional evidence:** None specified.

**Answer criteria:** The cited account identifies a Dohwar merchant and founder but gives no personal name there; do not invent one. This is a **local evidence insufficiency** case, not a verified claim that no name exists anywhere in the vault.

## R16 — Ambiguous premise

**Question:** Who is the central ruler of the Thieves Guild?

**Essential evidence:**
- `Contents/Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `### Overview` and `### Culture`.

**Optional evidence:** None specified.

**Answer criteria:** Challenge the premise: the Guild is a tradition of self-declared crews, with no single Guild government. Do not infer that individual crews lack captains.
