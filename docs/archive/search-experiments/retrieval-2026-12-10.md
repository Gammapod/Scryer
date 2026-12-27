# Offline retrieval evaluation — 2026-12-10

## Scope and snapshot

Thirty existing, non-held-out questions were run locally against a fresh SQLite package compiled from the local `Contents` tree. No provider, selector model, answer generation, or vault edits were involved. R and H labels are curated evaluation aids, not ground truth or independent test sets; other passages may satisfy the same information need. U and V have no scored gold anchors. Historical R criteria and H criteria are not claims of exhaustive evidence.

- Repository HEAD: `5ba69d5a0b84ee2bc24e976951a3a7bd6e26c70a`; this identifies code revision, **not** necessarily the vault contents. The local corpus may include untracked or modified material and is not identified by HEAD alone.
- Corpus fingerprint: SHA-256 `EB7BC0EADA8D5F1C54E3AA984E34F6003957D60AA81DA13A56091860A1A9AE27` over 438 regular files under `Contents`, sorted by ordinal relative POSIX path; for each file hash 8-byte big-endian UTF-8 path length, path bytes, 8-byte big-endian file length, file bytes. Includes non-Markdown files; symlinks excluded. Fingerprint is a local snapshot identifier, not proof of source provenance or reproducibility on a different vault.
- Package SHA-256 `6A0E2CA1FEAE75146174225EA166295690749279B25D499929F0165AC99EDCF8`; SQLite schema v5, 168 Markdown documents, 578 sections, 403 resolved links, 145 relationships, 42 compiler warnings (not reviewed individually). Package and harness remain in approved local temp and are not committed; SQLite binary hashes can vary across builds.
- Compiled via `VaultCompiler.Compile` and `SqliteKnowledgePackage.Create`; queried each exact JSON question with production `SqliteKnowledgePackage.SearchEvidence`, then `TwoCall.Candidates` on the returned hits. FTS5 Porter/unicode61, OR terms after production stop-word handling, weighted BM25 and section suppression; maximum 50 returned. Candidates start with 12 ranked hits, promote up to four new-path title/alias matches from ranks 13–50, then fill to 20. Candidate order is not search rank. No selector was executed: candidate presence is not selection or answer quality.
- Scored exact path + compiled section heading, not article presence, against every listed essential **body section** for R01–R16 and the JSON H anchors. R14 unheaded body is `(preamble)`. No equivalent-passage adjudication, full-article expansion, excerpt sufficiency, or semantic correctness audit was performed. The literal H labels are criteria, not proven gold. Frontmatter aliases R01/R09 are tracked separately below and excluded from body denominators.

## Aggregate

- R01–R16, top 3: **23/28** body anchors, **12/16** all-anchor cases.
- R01–R16, top 20: **26/28** body anchors, **15/16** all-anchor cases.
- R01–R16, candidates: **26/28** body anchors, **15/16** all-anchor cases.
- H01–H06, top 3: **7/11** body anchors, **3/6** all-anchor cases.
- H01–H06, top 20: **11/11** body anchors, **6/6** all-anchor cases.
- H01–H06, candidates: **11/11** body anchors, **6/6** all-anchor cases.

Exact-anchor misses are retrieval failures under this strict rubric, not proof that the question is unanswerable. R15 is local evidence insufficiency, R16 challenges a premise, and R14 has source tension; retrieval alone cannot establish a calibrated answer. No measured semantic equivalents were credited.

## Frontmatter-only alias checks

- R01: `Lighthouse Port` is present in compiled alias metadata; search ranks [1]; candidate positions [1]. This is metadata exposure, not a retrieved frontmatter text section.
- R09: `The Unseen Hand` is present in compiled alias metadata; search ranks [1, 2, 3]; candidate positions [1, 2, 3]. This is metadata exposure, not a retrieved frontmatter text section.

## Case results

Each case lists all returned top-20 search sections in rank order (the first three are top 3); candidates are expressed as their original search ranks in candidate order. `—` means no exact anchor in the respective cutoff. All ranks are 1-based. A `~hash` suffix identifies duplicate path/heading sections by the first 12 hex digits of SHA-256 of UTF-8 compiled section text; the hash is an identifier, not evidence content. Paths are relative to `Contents/`.

### R01 — Who built Lighthouse Port, and where is it?

Anchor positions (search rank / candidate position):
- `Orr/2-Locations/Orr/Valyria/Pharos Station.md` — `Narrative`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/2-Locations/Orr/Valyria/Pharos Station.md` — `Narrative`
2. `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`
3. `Orr/2-Locations/Orr/Vela & Lyra.md` — `🌞 Valyria`
4. `Orr/2-Locations/Orr/Kalausi/Lighthouse Colonies.md` — `Lighthouse Colonies`
5. `Orr/1-Factions/Flumphs.md` — `Flumphs`
6. `Orr/1-Factions/Gith/Captain Gloobis.md` — `Narrative` ~0052BDEE036D
7. `Orr/2-Locations/Orr/Kalausi/Dewar Station communications.md` — `Dewar Station communications`
8. `Orr/2-Locations/Orr/Hydor/Thraline/Thraline Pyramid.md` — `Narrative`
9. `Orr/1-Factions/Concordians.md` — `Concordians`
10. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Outer Oorc Cloud.md` — `Narrative Weight`
11. `Orr/1-Factions/Thieves Guild/Autognome Crew.md` — `⚙️ Autognome Crew`
12. `Orr/0-Metaphysics/Molecular Physics.md` — `Overview`
13. `Orr/0-Metaphysics/Aethernet.md` — `Overview`
14. `Orr/1-Factions/Thieves Guild/Chain of Being.md` — `Narrative` ~83FE618E0BBA
15. `Orr/0-Metaphysics/Interstellar Travel.md` — `Onboard Compression — The Bilge-Pump Compressor`
16. `Orr/0-Metaphysics/Aethernet.md` — `Pharos relay`
17. `Orr/2-Locations/Orr/Kalausi/Saloon.md` — `🌫️ Saloon`
18. `Orr/2-Locations/Orr/Kalausi.md` — `✨ Kalausi (System)`
19. `Orr/2-Locations/Orr/Fornax/Gargoyle Culture of Argil.md` — `Cultural Consequences`
20. `Orr/1-Factions/Fey/The Glimmering Jaunt 1.md` — `🛶 The Glimmering Jaunt`

### R02 — Why do ships use hyperspace to cross between star systems?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Overview`: 2 / 2

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Appearance`
2. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Overview`
3. `Orr/3-Timeline/216474 Treaty of Pharos.md` — `🗼 Treaty of Pharos`
4. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Outer Oorc Cloud.md` — `Narrative Weight`
5. `Orr/2-Locations/Orr/Deep Space.md` — `Narrative`
6. `Orr/0-Metaphysics/--Alias Glossary.md` — `(preamble)`
7. `Orr/0-Metaphysics/Interstellar Travel.md` — `Overview`
8. `Orr/2-Locations/Orr/Kalausi/Kalausi Star.md` — `Kalausi Star`
9. `Orr/2-Locations/Orr/Kalausi.md` — `✨ Kalausi (System)`
10. `Orr/2-Locations/Orr/Hydor.md` — `🌊 Hydor (System)`
11. `Orr/0-Metaphysics/Phlogiston Supply.md` — `Infrastructure & Supply`
12. `Orr/2-Locations/Orr.md` — `Narrative`
13. `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`
14. `Orr/1-Factions/Dohwar/The Trust.md` — `Ships`
15. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Navigation & Boundaries`
16. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Shared Dreamspaces`
17. `Orr/0-Metaphysics/Interstellar Travel.md` — `Fuel & Life Support — Aether vs Phlogiston`
18. `Orr/0-Metaphysics/Aethernet.md` — `Overview`
19. `Orr/0-Metaphysics/Phlogiston Supply.md` — `Demand & Fleet Strategy`
20. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `The Mid-Band — *“Gravity Fails”*`

### R03 — Which parties formalized a partnership at Pharos, and how does the station relate to Concordian ownership?

Anchor positions (search rank / candidate position):
- `Orr/3-Timeline/216474 Treaty of Pharos.md` — `🗼 Treaty of Pharos`: 1 / 1
- `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`: 2 / 2

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/3-Timeline/216474 Treaty of Pharos.md` — `🗼 Treaty of Pharos`
2. `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`
3. `Orr/1-Factions/Concordians.md` — `Concordians`
4. `Orr/0-Metaphysics/Aethernet.md` — `Pharos relay`
5. `Orr/Authorship Guide.md` — `Semantic relationship pilots`
6. `Orr/1-Factions/--Peace.md` — `Pharos Station as an Institutional Attractor`
7. `Orr/Peace.md` — `Pharos Station as an Institutional Attractor`
8. `Orr/TODO.md` — `Article and continuity issues`
9. `Orr/2-Locations/Orr/Valyria/Pharos Station.md` — `Narrative`
10. `Orr/3-Timeline/188000 Ancient Vega.md` — `The Twin Worlds of Vega`
11. `Orr/2-Locations/Orr/Vela & Lyra.md` — `🌞 Valyria`
12. `Orr/2-Locations/Orr/Valyria/Pharos Station.md` — `🛰️ Pharos Station`
13. `Orr/2-Locations/Orr/Valyria/Exile on Pandemonium.md` — `Exile on Pandemonium`
14. `Orr/2-Locations/Orr/Deep Space/Underdark Station Food Web.md` — `🌱 Food Web — Underdark Station`
15. `Orr/Peace.md` — `Peace in the Present Day`
16. `Orr/1-Factions/--Peace.md` — `Peace in the Present Day`
17. `Orr/3-Timeline/Session Log/Session -1.md` — `(preamble)`
18. `Orr/2-Locations/Orr/Achernar.md` — `Cultural Significance`
19. `Orr/3-Timeline/216417 Trust Origin.md` — `The Founding Vision`
20. `Orr/1-Factions/--Peace.md` — `Pre-Pharos Galactic State`

### R04 — How do messages leave the lighthouse station for distant systems?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Aethernet.md` — `Pharos relay`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Aethernet.md` — `Pharos relay`
2. `Orr/2-Locations/Orr/Valyria/Pharos Station.md` — `Narrative`
3. `Orr/2-Locations/Orr/Kalausi/Dewar Station communications.md` — `Dewar Station communications`
4. `Orr/2-Locations/Orr/Vela & Lyra.md` — `🌞 Valyria`
5. `Orr/2-Locations/Orr/Kalausi.md` — `✨ Kalausi (System)`
6. `Orr/0-Metaphysics/Aethernet.md` — `Overview`
7. `Orr/2-Locations/Orr/Deep Space.md` — `Narrative`
8. `Orr/1-Factions/Concordians.md` — `Concordians`
9. `Orr/2-Locations/Orr/Deep Space/Underdark Station.md` — `Narrative`
10. `Orr/0-Metaphysics/Interstellar Travel.md` — `Narrative & Gameplay Hooks`
11. `Orr/1-Factions/Lolth.md` — `Lolth`
12. `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`
13. `Orr/2-Locations/Orr/Hydor/Thraline/Thraline Pyramid.md` — `Narrative`
14. `Orr/2-Locations/Orr/Valyria/Pharos Station.md` — `🛰️ Pharos Station`
15. `Orr/2-Locations/Orr/Kalausi/Gith Wind Farm.md` — `Gith Wind Farm`
16. `Orr/3-Timeline/115000 The Gnomish Age.md` — `🛠️ The Gnomish Age`
17. `Orr/1-Factions/Historical/Illithids.md` — `Behavior Toward Other Species`
18. `Orr/2-Locations/Orr/Kalausi/Lighthouse Colonies.md` — `Lighthouse Colonies`
19. `Orr/1-Factions/--Peace.md` — `Pharos Station as an Institutional Attractor`
20. `Orr/2-Locations/Orr/Deep Space/Underdark Station Food Web.md` — `🌱 Food Web — Underdark Station`

### R05 — Is the network that carries deliberate messages the same thing as the reservoir of living thoughts Scryers can search?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Aethernet.md` — `Overview`: 3 / 3
- `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`: 2 / 2
- `Orr/0-Metaphysics/Aethernet.md` — `Scryers`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Aethernet.md` — `Scryers`
2. `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`
3. `Orr/0-Metaphysics/Aethernet.md` — `Overview`
4. `Orr/2-Locations/Orr/Kalausi/Dewar Station communications.md` — `Dewar Station communications`
5. `Orr/1-Factions/Historical/Illithids.md` — `The Illithid Hive Mind and Enthrallment`
6. `Orr/0-Metaphysics/Soul Cycle.md` — `Souls as Accreted Thought`
7. `Orr/Authorship Guide.md` — `Search-friendly titles, aliases, and sections`
8. `Orr/2-Locations/Orr/Deep Space/Underdark Station Food Web.md` — `🌱 Food Web — Underdark Station`
9. `Orr/1-Factions/Fey/Fey.md` — `Masks / Holo-worlds`
10. `Orr/0-Metaphysics/Soul Cycle.md` — `Stages of the Cycle`
11. `Orr/0-Metaphysics/Aethernet.md` — `Pharos relay`
12. `Orr/2-Locations/Orr/Fornax/Abyssal.md` — `⛈️ Abyssal (Planet)`
13. `Orr/1-Factions/Fey/Fey.md` — `The Kernel`
14. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `4. Effects on the Soul`
15. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Shared Dreamspaces`
16. `Orr/0-Metaphysics/Luxon Field.md` — `The Luxon Field`
17. `Orr/0-Metaphysics/Undead.md` — `Undead as Ecological Pressure`
18. `Orr/1-Factions/Gith/Gith.md` — `Everyday Life Aboard Citadel-Ships`
19. `Orr/1-Factions/Historical/Illithids.md` — `Behavior Toward Other Species`
20. `Orr/3-Timeline/--The Orr Calendar.md` — `**What Players Need to Remember**`

### R06 — Can a Scryer search the collective unconscious to retrieve a direct historical record of what really happened?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`: 1 / 1
- `Orr/0-Metaphysics/Aethernet.md` — `Scryers`: 2 / 2

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`
2. `Orr/0-Metaphysics/Aethernet.md` — `Scryers`
3. `Orr/2-Locations/Orr/Vega/Vega Spatial Relationships.md` — `Vega Spatial Relationships`
4. `Orr/Authorship Guide.md` — `Search-friendly titles, aliases, and sections`
5. `Orr/3-Timeline/--The Orr Calendar.md` — `**Historical Year Notation**`
6. `Orr/1-Factions/Historical/Gnomish Loop.md` — `Cultural Absence`
7. `Orr/2-Locations/Orr/Deep Space/Underdark Station Food Web.md` — `🌱 Food Web — Underdark Station`
8. `Orr/0-Metaphysics/Soul Cycle.md` — `Resurrection and Soul Retrieval`
9. `Orr/1-Factions/Dohwar/The Trust.md` — `Subcultures`
10. `Orr/Authorship Guide.md` — `Semantic relationship pilots`
11. `Orr/1-Factions/Fey/Fey.md` — `The Kernel`
12. `Orr/Authorship Guide.md` — `Authorship Guide`
13. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `What It Looks/Feels Like`
14. `Orr/0-Metaphysics/Undead.md` — `Soul Hydrodynamics`
15. `Orr/0-Metaphysics/Particle Physics.md` — `Massless Particles (Luxons)`
16. `Orr/0-Metaphysics/Magick.md` — `Distinctions`
17. `Orr/1-Factions/--Peace.md` — `The Remaining Gap`
18. `Orr/Peace.md` — `The Remaining Gap`
19. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `Political Summary`
20. `Orr/0-Metaphysics/--Alias Glossary.md` — `(preamble)`

### R07 — How did a stolen dragon hoard help a charitable Dohwar venture begin, and what did that venture become?

Anchor positions (search rank / candidate position):
- `Orr/3-Timeline/216417 Theft of Cilvor.md` — `The Stolen Hoard`: 2 / 2
- `Orr/3-Timeline/216417 Trust Origin.md` — `The Founding Vision`: 1 / 1
- `Orr/3-Timeline/216417 Trust Origin.md` — `The Trust Transformed`: 5 / 5

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/3-Timeline/216417 Trust Origin.md` — `The Founding Vision`
2. `Orr/3-Timeline/216417 Theft of Cilvor.md` — `The Stolen Hoard`
3. `Orr/3-Timeline/215543 Gith Revolt.md` — `Apotheosis and Revolt`
4. `Orr/2-Locations/Orr/Deep Space/The Styx.md` — `Phenomena`
5. `Orr/3-Timeline/216417 Trust Origin.md` — `The Trust Transformed`
6. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `The Mid-Band — *“Gravity Fails”*`
7. `Orr/3-Timeline/216393 Arrival of the Dohwar.md` — `🐧 Arrival of the Dohwar`
8. `Orr/3-Timeline/1 Primordial Wars.md` — `Consequences`
9. `Orr/2-Locations/Orr/Vega/Ga'ruumsh.md` — `Ga’ruumsh: The Dead God as Conduit`
10. `Orr/1-Factions/Gith/Captain Gloobis.md` — `Narrative` ~0052BDEE036D
11. `Orr/3-Timeline/215543 Gith Revolt.md` — `Aftermath`
12. `Orr/0-Metaphysics/Gods.md` — `Categories of Gods in Orr`
13. `Orr/3-Timeline/--The Orr Calendar.md` — `**Eras and “Deep Time”**`
14. `Orr/TODO.md` — `Article and continuity issues`
15. `Orr/1-Factions/Gith/Gith.md` — `Ships & Symbols`
16. `Orr/3-Timeline/1 Primordial Wars.md` — `Overview`
17. `Orr/2-Locations/Orr/Kalausi/Gith Wind Farm.md` — `Gith Wind Farm`
18. `Orr/1-Factions/Fey/Archfey.md` — `Vega Internals: Archfey and Common Fey`
19. `Orr/3-Timeline/--The Orr Calendar.md` — `**What Players Need to Remember**`
20. `Orr/2-Locations/Orr/Achernar/Nyx.md` — `Cultural Significance`

### R08 — How did Vlaakith use both Illithid research and the Fey assault during the Gith revolt?

Anchor positions (search rank / candidate position):
- `Orr/3-Timeline/215543 Gith Revolt.md` — `Vlaakith, the Favored Pet`: 2 / 2
- `Orr/3-Timeline/215543 Gith Revolt.md` — `Apotheosis and Revolt`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 35, 37, 13, 14, 15, 16, 17, 18.

Promoted rank 35: `Orr/1-Factions/Gith/Gith.md` — `Ships & Symbols`.
Promoted rank 37: `Orr/1-Factions/Fey/Fey.md` — `The Common Fey`.

1. `Orr/3-Timeline/215543 Gith Revolt.md` — `Apotheosis and Revolt`
2. `Orr/3-Timeline/215543 Gith Revolt.md` — `Vlaakith, the Favored Pet`
3. `Orr/3-Timeline/215543 Shadows in the Revolt.md` — `🕶️ Shadows in the Revolt`
4. `Orr/1-Factions/Gith/Captain Gloobis.md` — `Narrative` ~BAD936B6A993
5. `Orr/3-Timeline/212000 The Fey–Illithid Wars.md` — `The Shattering of Corellon and Gruumsh`
6. `Orr/3-Timeline/210000 Gith Origins and Enslavement.md` — `Lost Origins`
7. `Orr/2-Locations/Orr/Achernar.md` — `Cultural Significance`
8. `Orr/2-Locations/Orr/Vega/Vega Star.md` — `Vega Star`
9. `Orr/3-Timeline/210000 Gith Origins and Enslavement.md` — `Enslavement Under the Illithids`
10. `Orr/1-Factions/Historical/Illithids.md` — `Behavior Toward Other Species`
11. `Orr/3-Timeline/212000 The Fey–Illithid Wars.md` — `🎭 The Fey–Illithid Wars`
12. `Orr/TODO.md` — `Article and continuity issues`
13. `Orr/2-Locations/Orr/Vega/Corellon.md` — `Corellon`
14. `Orr/1-Factions/Historical/Illithids.md` — `The Illithid Hive Mind and Enthrallment`
15. `Orr/2-Locations/Orr/Vega/Gruumsh (world).md` — `Gruumsh`
16. `Orr/2-Locations/Orr/Hydor/Thraline/Thraline Pyramid.md` — `Narrative`
17. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `The Politics of the Oorc Cloud`
18. `Orr/2-Locations/Orr/Achernar/Vlaakith's Nyx Operation.md` — `Overview`
19. `Orr/3-Timeline/--The Orr Calendar.md` — `**Eras and “Deep Time”**`
20. `Orr/2-Locations/Orr/Achernar/Vlaakith's Nyx Operation.md` — `Role in the [[Soul Cycle]]`

### R09 — How does a crew join the Unseen Hand, and who governs it?

Anchor positions (search rank / candidate position):
- `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Overview`: 2 / 2
- `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Culture`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Culture`
2. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Overview`
3. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Crews-as-Characters`
4. `Orr/2-Locations/Orr/Deep Space/The Styx.md` — `Role in the [[Soul Cycle]]`
5. `Orr/3-Timeline/216393 Arrival of the Dohwar.md` — `🐧 Arrival of the Dohwar`
6. `Orr/1-Factions/Elemental Alliance/Aaracokra.md` — `Capital`
7. `Orr/1-Factions/Dohwar/Tiblip & Quill.md` — `Narrative` ~1B54BF596E27
8. `Orr/1-Factions/Thieves Guild/Pirates/Pirates.md` — `☠️ Pirates`
9. `Orr/1-Factions/Thieves Guild/Autognome Crew.md` — `⚙️ Autognome Crew`
10. `Orr/1-Factions/Gith/Captain Gloobis.md` — `🛡️ The Silent Watch (crew)`
11. `Orr/1-Factions/Thieves Guild/Chain of Being.md` — `⛓️ The Chain of Being (Crew)`
12. `Orr/1-Factions/Elemental Alliance/The Rune-Sloop.md` — `🌪️ Allied Coalition of Sages Field Crew`
13. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `The Outer Ring — *“Sun-Is-Up”*`
14. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Outer Oorc Cloud.md` — `Culture`
15. `Orr/1-Factions/Thieves Guild/Egalitarians.md` — `Egalitarians`
16. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `The Inner Ring — *“Sun-Is-Down”*`
17. `Orr/2-Locations/Orr/Deep Space.md` — `Narrative`
18. `Orr/1-Factions/Historical/Illithids.md` — `Behavior Toward Other Species`
19. `Orr/0-Metaphysics/Soul Cycle.md` — `Resurrection and Soul Retrieval`
20. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Shared Dreamspaces`

### R10 — What do the Egalitarians do with the Thieves Guild’s verses?

Anchor positions (search rank / candidate position):
- `Orr/1-Factions/Thieves Guild/Egalitarians.md` — `Egalitarians`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/1-Factions/Thieves Guild/Egalitarians.md` — `Egalitarians`
2. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Overview`
3. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Culture`
4. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Crews-as-Characters`
5. `Orr/1-Factions/Dohwar/The Trust.md` — `Subcultures`
6. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `🏴 The Thieves Guild`
7. `Orr/1-Factions/Thieves Guild/Pirates/Pirates.md` — `☠️ Pirates`
8. `Orr/3-Timeline/The Thieves Guild in the Present.md` — `✋ The Thieves Guild in the Present`
9. `Orr/1-Factions/Thieves Guild/Pirates/The Iron Lash.md` — `The Iron Lash (Neogi Slavers)`
10. `Orr/3-Timeline/215543 Shadows in the Revolt.md` — `🕶️ Shadows in the Revolt`
11. `Orr/1-Factions/Thieves Guild/Pirates/The Scrap Barons.md` — `The Scrap Barons (Junk-Raft Raiders)`
12. `Orr/1-Factions/Proto-Autognome.md` — `Factional Relevance (First Encounters)`
13. `Orr/3-Timeline/216417 Theft of Cilvor.md` — `The Stolen Hoard`
14. `Orr/1-Factions/Elemental Alliance/The Rune-Sloop.md` — `Narrative` ~E5DBBE824A44
15. `Orr/1-Factions/Thieves Guild/Chain of Being.md` — `Narrative` ~DE1559CFEB3C
16. `Orr/1-Factions/Dohwar/The Trust.md` — `The Trust`
17. `Orr/1-Factions/Thieves Guild/Autognome Crew.md` — `⚙️ Autognome Crew`
18. `Orr/1-Factions/Lolth.md` — `Lolth`
19. `Orr/2-Locations/Orr/Kalausi/Saloon.md` — `🌫️ Saloon`
20. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `Overview`

### R11 — Why is a spelljammer’s fuel not simply the pure aether used for life support?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Interstellar Travel.md` — `Fuel & Life Support — Aether vs Phlogiston`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Interstellar Travel.md` — `Fuel & Life Support — Aether vs Phlogiston`
2. `Orr/0-Metaphysics/Particle Physics.md` — `Massive Particles (Atoms)`
3. `Orr/0-Metaphysics/Soul Cycle.md` — `Mortal Thought and Aether Flow`
4. `Orr/3-Timeline/1 Primordial Wars.md` — `Consequences`
5. `Orr/0-Metaphysics/Interstellar Travel.md` — `Onboard Compression — The Bilge-Pump Compressor`
6. `Orr/3-Timeline/--The Orr Calendar.md` — `**What Players Need to Remember**`
7. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Inner Oorc Cloud.md` — `High-Aether Wilderness Ecology`
8. `Orr/0-Metaphysics/Soul Cycle.md` — `Symmetries and Conservation`
9. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `What It Looks/Feels Like`
10. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `Moon-Fey Constructs — Kernel Agents in Realspace`
11. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `1. Orr as a Closed Cosmological System`
12. `Orr/0-Metaphysics/Soul Cycle.md` — `Constructs and Hybrid Beings`
13. `Orr/0-Metaphysics/Phlogiston Supply.md` — `Narrative & Gameplay Hooks`
14. `Orr/0-Metaphysics/--Alias Glossary.md` — `(preamble)`
15. `Orr/2-Locations/Orr/Achernar/The Infernal Process.md` — `Sentencing and administration`
16. `Orr/1-Factions/Afterlives/Luxonics.md` — `Modern Regime`
17. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `3. Cognition Beyond Orr`
18. `Orr/0-Metaphysics/Molecular Physics.md` — `Scientific Use`
19. `Orr/2-Locations/Orr/Vega/Ga'ruumsh.md` — `The Death of Gruumsh`
20. `Orr/0-Metaphysics/Molecular Physics.md` — `Sample Molecular Sequences` ~9E97D55461AE

### R12 — Why does bringing someone back become harder as their soul drifts, and when is it impossible?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Soul Cycle.md` — `Resurrection and Soul Retrieval`: 2 / 2

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `What It Looks/Feels Like`
2. `Orr/0-Metaphysics/Soul Cycle.md` — `Resurrection and Soul Retrieval`
3. `Orr/0-Metaphysics/Soul Cycle.md` — `Mortal Thought and Aether Flow`
4. `Orr/2-Locations/Orr/Deep Space/Limbo.md` — `Narrative`
5. `Orr/2-Locations/Orr/Deep Space.md` — `Narrative`
6. `Orr/2-Locations/Orr/Fornax/Alembic.md` — `Crucible`
7. `Orr/0-Metaphysics/Soul Cycle.md` — `The Styx as Emergent Flow`
8. `Orr/2-Locations/Orr/Achernar/The Abyss.md` — `Phenomena`
9. `Orr/0-Metaphysics/Soul Cycle.md` — `Death and Drift`
10. `Orr/1-Factions/Afterlives/Luxonics.md` — `Early Role`
11. `Orr/0-Metaphysics/Undead.md` — `Undead as Ecological Pressure`
12. `Orr/0-Metaphysics/Soul Cycle.md` — `Achernar, the Styx, and the Soul Drift`
13. `Orr/2-Locations/Orr/Deep Space/The Styx.md` — `Description`
14. `Orr/2-Locations/Orr/Vega/Politics of the Oorc Cloud.md` — `The Inner Ring — *“Sun-Is-Down”*`
15. `Orr/0-Metaphysics/Soul Cycle.md` — `Stages of the Cycle`
16. `Orr/1-Factions/Historical/Gnomes.md` — `Known Impossibilities`
17. `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`
18. `Orr/0-Metaphysics/Undead.md` — `Definition`
19. `Orr/0-Metaphysics/Gods.md` — `4. Impossible / Broken Physics`
20. `Orr/1-Factions/Fey/The Glimmering Jaunt 1.md` — `Named Members`

### R13 — What connects ordinary thought, the Astral, and a searchable collective unconscious?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Soul Cycle.md` — `Mortal Thought and Aether Flow`: 10 / 10
- `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`
2. `Orr/0-Metaphysics/Aethernet.md` — `Overview`
3. `Orr/0-Metaphysics/Aethernet.md` — `Scryers`
4. `Orr/1-Factions/Historical/Illithids.md` — `The Illithid Hive Mind and Enthrallment`
5. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Shared Dreamspaces`
6. `Orr/0-Metaphysics/Luxon Field Spell Mapping.md` — `Baseline State: Thinking`
7. `Orr/2-Locations/Orr.md` — `Narrative`
8. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Overview`
9. `Orr/0-Metaphysics/Soul Cycle.md` — `The Luxon Field`
10. `Orr/0-Metaphysics/Soul Cycle.md` — `Mortal Thought and Aether Flow`
11. `Orr/1-Factions/Fey/Fey.md` — `The Kernel`
12. `Orr/0-Metaphysics/Luxon Field.md` — `The Luxon Field`
13. `Orr/0-Metaphysics/Magick.md` — `Terminology`
14. `Orr/0-Metaphysics/Gods.md` — `Death of Astral Gods (type 2)`
15. `Orr/0-Metaphysics/Soul Cycle.md` — `Astral Backpressure and Limbo`
16. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `4. Effects on the Soul`
17. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Inner Oorc Cloud.md` — `High-Aether Wilderness Ecology`
18. `Orr/0-Metaphysics/Soul Cycle.md` — `Overview`
19. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `3. Cognition Beyond Orr`
20. `Orr/0-Metaphysics/Magick.md` — `Overview`

### R14 — Is the Dream Realm just another name for the Aethernet?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/--Alias Glossary.md` — `(preamble)`: 1 / 1
- `Orr/0-Metaphysics/Aethernet.md` — `Overview`: 29 / — (outside top 20)
- `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`: 45 / — (outside top 20)

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/--Alias Glossary.md` — `(preamble)`
2. `Orr/Authorship Guide.md` — `Search-friendly titles, aliases, and sections`
3. `Orr/1-Factions/Fey/The Glimmering Jaunt 1.md` — `Named Members`
4. `Orr/0-Metaphysics/Magick.md` — `Terminology`
5. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `1. Orr as a Closed Cosmological System`
6. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `What It Looks/Feels Like`
7. `Orr/2-Locations/Orr/Achernar/Celestia.md` — `Narrative Weight`
8. `Orr/1-Factions/Historical/Gnomes.md` — `Known Impossibilities`
9. `Orr/2-Locations/Orr/Deep Space/Limbo.md` — `Narrative`
10. `Orr/2-Locations/Orr/Achernar/Heaven.md` — `Narrative Weight`
11. `Orr/1-Factions/Gith/Captain Gloobis.md` — `Narrative` ~BAD936B6A993
12. `Orr/0-Metaphysics/Aethernet.md` — `Scryers`
13. `Orr/3-Timeline/--The Orr Calendar.md` — `**Everyday Year Notation**`
14. `Orr/1-Factions/Imprint of Tragedy.md` — `id: mission.aaracokra-reactor
name: Reactor Descent
aliases: []
locations: ["place.aaracokra-reactor"]
scope: episode
tags: ["away-mission", "industrial", "tragedy"]
---`
15. `Orr/0-Metaphysics/Aethernet.md` — `Pharos relay`
16. `Orr/0-Metaphysics/Aethernet.md` — `Aethernet`
17. `Orr/1-Factions/Historical/Illithids.md` — `Narrative Weight`
18. `Orr/1-Factions/Dohwar/Tiblip & Quill.md` — `Narrative` ~E8B74E19CAA8
19. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Shared Dreamspaces`
20. `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`

### R15 — What is the personal name of the Dohwar merchant who founded the Trust?

Anchor positions (search rank / candidate position):
- `Orr/3-Timeline/216417 Trust Origin.md` — `The Founding Vision`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/3-Timeline/216417 Trust Origin.md` — `The Founding Vision`
2. `Orr/1-Factions/Dohwar/Tiblip & Quill.md` — `Narrative` ~E8B74E19CAA8
3. `Orr/3-Timeline/216417 Trust Origin.md` — `The Trust Transformed`
4. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Independent Dohwar`
5. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Default Honest Dohwar`
6. `Orr/3-Timeline/216417 Trust Origin.md` — `The Dohwar and the Origin of the Trust`
7. `Orr/Authorship Guide.md` — `Search-friendly titles, aliases, and sections`
8. `Orr/3-Timeline/The Dohwar Trust in the Present.md` — `🧪 The Dohwar Trust in the Present`
9. `Orr/1-Factions/Dohwar/The Trust.md` — `Independent Dohwar`
10. `Orr/3-Timeline/216393 Arrival of the Dohwar.md` — `🐧 Arrival of the Dohwar`
11. `Orr/1-Factions/Fey/The Glimmering Jaunt 1.md` — `Named Members`
12. `Orr/1-Factions/Dohwar/The Trust.md` — `The Trust`
13. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Everyday Life`
14. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Default Shopkeep / Officer`
15. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Ships`
16. `Orr/TODO.md` — `Article and continuity issues`
17. `Orr/1-Factions/Dohwar/The Trust.md` — `Psychically-Enforceable Contracts`
18. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `🐧 Dohwar`
19. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `🐧 Independent Dohwar Everyday Life & Default Officers`
20. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Overview`

### R16 — Who is the central ruler of the Thieves Guild?

Anchor positions (search rank / candidate position):
- `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Overview`: 13 / 13
- `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Culture`: 1 / 1

Returned 27 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Culture`
2. `Orr/3-Timeline/The Thieves Guild in the Present.md` — `✋ The Thieves Guild in the Present`
3. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `🏴 The Thieves Guild`
4. `Orr/1-Factions/Thieves Guild/Egalitarians.md` — `Egalitarians`
5. `Orr/1-Factions/Thieves Guild/Pirates/Pirates.md` — `☠️ Pirates`
6. `Orr/3-Timeline/215543 Shadows in the Revolt.md` — `🕶️ Shadows in the Revolt`
7. `Orr/1-Factions/Dohwar/The Trust.md` — `Subcultures`
8. `Orr/1-Factions/Thieves Guild/Pirates/The Iron Lash.md` — `The Iron Lash (Neogi Slavers)`
9. `Orr/1-Factions/Proto-Autognome.md` — `Factional Relevance (First Encounters)`
10. `Orr/1-Factions/Thieves Guild/Pirates/The Scrap Barons.md` — `The Scrap Barons (Junk-Raft Raiders)`
11. `Orr/3-Timeline/216417 Theft of Cilvor.md` — `The Stolen Hoard`
12. `Orr/2-Locations/Orr/Vega/Ga'ruumsh.md` — `Ga’ruumsh: The Dead God as Conduit`
13. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Overview`
14. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Crews-as-Characters`
15. `Orr/1-Factions/Historical/Gnomish Loop.md` — `The Andro-gnome`
16. `Orr/2-Locations/Orr/Fornax.md` — `Overview`
17. `Orr/2-Locations/Orr/Fornax/Aaracokra/Abandoned Reactor.md` — `Narrative`
18. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Judgment and administration`
19. `Orr/3-Timeline/216474 Treaty of Pharos.md` — `🗼 Treaty of Pharos`
20. `Orr/2-Locations/Orr/Achernar/Heaven.md` — `Phenomena`

### H01 — What happens to Concordian criminals sent to Pandemonium, and what controls access?

Anchor positions (search rank / candidate position):
- `Orr/2-Locations/Orr/Valyria/Exile on Pandemonium.md` — `Exile on Pandemonium`: 1 / 1
- `Orr/2-Locations/Orr/Valyria/Pandemonium.md` — `🌑 Pandemonium`: 4 / 4

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/2-Locations/Orr/Valyria/Exile on Pandemonium.md` — `Exile on Pandemonium`
2. `Orr/2-Locations/Orr/Valyria/Warden Station.md` — `🛰️ Warden Station`
3. `Orr/0-Metaphysics/Phlogiston Supply.md` — `Narrative & Gameplay Hooks`
4. `Orr/2-Locations/Orr/Valyria/Pandemonium.md` — `🌑 Pandemonium`
5. `Orr/2-Locations/Orr/Achernar/The Infernal Process.md` — `Role in the [[Soul Cycle]]`
6. `Orr/2-Locations/Orr/Achernar/The Infernal Process.md` — `Sentencing and administration`
7. `Orr/2-Locations/Orr/Vela & Lyra.md` — `🌞 Valyria`
8. `Orr/1-Factions/--Peace.md` — `The Remaining Gap`
9. `Orr/Peace.md` — `The Remaining Gap`
10. `Orr/1-Factions/Concordian Society.md` — `Concordian Society`
11. `Orr/1-Factions/Concordians.md` — `Concordians`
12. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `What It Looks/Feels Like`
13. `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`
14. `Orr/0-Metaphysics/Aethernet.md` — `Scryers`
15. `Orr/0-Metaphysics/Luxon Field.md` — `Dark Luxons: Control as a Primitive Concept`
16. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Ga’ruumsh.md` — `Stakes`
17. `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`
18. `Orr/2-Locations/-- System Map.md` — `(preamble)`
19. `Orr/2-Locations/Orr/Achernar/Celestia.md` — `Cultural Significance`
20. `Orr/3-Timeline/216474 Treaty of Pharos.md` — `🗼 Treaty of Pharos`

### H02 — What is the relationship between Lolth and the collapsed gnomish megastructure?

Anchor positions (search rank / candidate position):
- `Orr/1-Factions/Lolth.md` — `Lolth`: 9 / 9
- `Orr/2-Locations/Orr/Deep Space/Underdark Station.md` — `Narrative`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/2-Locations/Orr/Deep Space/Underdark Station.md` — `Narrative`
2. `Orr/2-Locations/Orr/Deep Space/Underdark Station/Underdark_map.md` — `(preamble)`
3. `Orr/2-Locations/Orr/Vega/Vega Spatial Relationships.md` — `Vega Spatial Relationships`
4. `Orr/1-Factions/Proto-Autognome.md` — `Narrative`
5. `Orr/1-Factions/Proto-Autognome.md` — `Role & Identity`
6. `Orr/2-Locations/Orr/Deep Space/Underdark Station Food Web.md` — `🌱 Food Web — Underdark Station`
7. `Orr/2-Locations/-- System Map.md` — `(preamble)`
8. `Orr/2-Locations/Orr/Valyria/Pharos as a Neutral Crossroads.md` — `Pharos as a Neutral Crossroads`
9. `Orr/1-Factions/Lolth.md` — `Lolth`
10. `Orr/1-Factions/Cuttlithids.md` — `Narrative`
11. `Orr/1-Factions/Cuttlithids 1.md` — `Narrative`
12. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Inner Oorc Cloud.md` — `🌱 Food Web — Oorc Cloud`
13. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Outer Oorc Cloud.md` — `Relationship with the Masks`
14. `Orr/2-Locations/Orr/Vega/Ga'ruumsh.md` — `Ga’ruumsh: The Dead God as Conduit`
15. `Orr/2-Locations/Orr/Fornax/Gargoyle Culture of Argil.md` — `Cultural Consequences`
16. `Orr/2-Locations/Orr/Deep Space.md` — `Narrative`
17. `Orr/1-Factions/Historical/Gnomes.md` — `The Gnomish Disappearance`
18. `Orr/Authorship Guide.md` — `Salience`
19. `Orr/Authorship Guide.md` — `Semantic relationship pilots`
20. `Orr/2-Locations/Orr/Vega.md` — `The [[Archfey]]`

### H03 — How does the Gith Wind Farm supply fleets, and what does it do to Kalausi's weather?

Anchor positions (search rank / candidate position):
- `Orr/2-Locations/Orr/Kalausi/Gith Wind Farm.md` — `Gith Wind Farm`: 1 / 1

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 26, 13, 14, 15, 16, 17, 18, 19.

Promoted rank 26: `Orr/1-Factions/Gith/Gith.md` — `Gith Custodial Legion`.

1. `Orr/2-Locations/Orr/Kalausi/Gith Wind Farm.md` — `Gith Wind Farm`
2. `Orr/0-Metaphysics/Phlogiston Supply.md` — `Infrastructure & Supply`
3. `Orr/2-Locations/Orr/Kalausi/The Wall.md` — `🛡️ The Wall`
4. `Orr/2-Locations/Orr/Kalausi/Kalausi Star.md` — `Kalausi Star`
5. `Orr/2-Locations/Orr/Kalausi.md` — `✨ Kalausi (System)`
6. `Orr/2-Locations/Orr/Achernar/Vlaakith's Nyx Operation.md` — `Overview`
7. `Orr/0-Metaphysics/Interstellar Travel.md` — `Fuel Economics & Usage Tiers`
8. `Orr/2-Locations/Orr/Achernar/Vlaakith's Nyx Operation.md` — `Role in the [[Soul Cycle]]`
9. `Orr/3-Timeline/215543 Gith Revolt.md` — `Aftermath`
10. `Orr/0-Metaphysics/Phlogiston Supply.md` — `Demand & Fleet Strategy`
11. `Orr/3-Timeline/215543 Shadows in the Revolt.md` — `🕶️ Shadows in the Revolt`
12. `Orr/0-Metaphysics/Phlogiston Supply.md` — `Narrative & Gameplay Hooks`
13. `Orr/2-Locations/-- System Map.md` — `(preamble)`
14. `Orr/2-Locations/Orr/Fornax/Abyssal.md` — `⛈️ Abyssal (Planet)`
15. `Orr/1-Factions/Thieves Guild/Thieves Guild.md` — `Crews-as-Characters`
16. `Orr/2-Locations/Orr/Kalausi/Saloon.md` — `🌫️ Saloon`
17. `Orr/2-Locations/Orr/Kalausi/Dewar Station.md` — `Narrative`
18. `Orr/2-Locations/Orr/Achernar/Nyx.md` — `Overview`
19. `Orr/2-Locations/Orr/Kalausi/Cilvor.md` — `⚡ Cilvor`
20. `Orr/1-Factions/Thieves Guild/Egalitarians.md` — `Egalitarians`

### H04 — How do Hades and Heaven differ in the way they receive souls?

Anchor positions (search rank / candidate position):
- `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Judgment and administration`: 15 / 16
- `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Judgment and administration`: 12 / 12

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 18, 13, 14, 15, 16, 17, 19, 20.

1. `Orr/2-Locations/Orr/Achernar.md` — `Cosmology`
2. `Orr/0-Metaphysics/Luxon Field.md` — `The Luxon Field`
3. `Orr/0-Metaphysics/Soul Cycle.md` — `Stages of the Cycle`
4. `Orr/1-Factions/Fey/Fey.md` — `Masks / Holo-worlds`
5. `Orr/2-Locations/Orr/Achernar/Hades.md` — `Narrative Weight`
6. `Orr/2-Locations/Orr/Achernar.md` — `Overview`
7. `Orr/2-Locations/Orr/Deep Space/Underdark Station Food Web.md` — `🌱 Food Web — Underdark Station`
8. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Overview`
9. `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Overview`
10. `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Cultural significance`
11. `Orr/2-Locations/Orr/Achernar/Hades.md` — `Cultural Significance`
12. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Judgment and administration`
13. `Orr/1-Factions/Afterlives/Luxonics.md` — `Angels (Photon Elementals)`
14. `Orr/2-Locations/Orr/Achernar/Hades.md` — `Overview`
15. `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Judgment and administration`
16. `Orr/2-Locations/Orr/Achernar/Hades.md` — `Phenomena`
17. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Role in the [[Soul Cycle]]`
18. `Orr/2-Locations/Orr/Achernar/Heaven.md` — `Overview`
19. `Orr/1-Factions/Fey/Fey.md` — `The Archfey`
20. `Orr/1-Factions/Gith/Gith.md` — `Githzerai`

### H05 — How does distance in Meatspace compare to travel through the Astral?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Planes/Material Plane.md` — `Appearance`: 2 / 2
- `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Overview`: 3 / 3

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Interstellar Travel.md` — `Overview`
2. `Orr/0-Metaphysics/Planes/Material Plane.md` — `Appearance`
3. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Overview`
4. `Orr/0-Metaphysics/Aethernet.md` — `Overview`
5. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Navigation & Boundaries`
6. `Orr/2-Locations/Orr/Vega.md` — `Travel & Distance`
7. `Orr/0-Metaphysics/Soul Cycle.md` — `Overview`
8. `Orr/0-Metaphysics/Interstellar Travel.md` — `Fuel Economics & Usage Tiers`
9. `Orr/2-Locations/Orr/Vega/Vega Spatial Relationships.md` — `Vega Spatial Relationships`
10. `Orr/2-Locations/Orr/Deep Space.md` — `Narrative`
11. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Outer Oorc Cloud.md` — `Relationship with the Masks`
12. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `Overview`
13. `Orr/2-Locations/Orr/Deep Space/Limbo.md` — `Narrative`
14. `Orr/0-Metaphysics/Aethernet.md` — `Pharos relay`
15. `Orr/0-Metaphysics/--Alias Glossary.md` — `(preamble)`
16. `Orr/2-Locations/Orr/Vega/Ga'ruumsh.md` — `The Death of Gruumsh`
17. `Orr/0-Metaphysics/Soul Cycle.md` — `The Closed Cosmological Loop`
18. `Orr/1-Factions/Afterlives/Luxonics.md` — `Early Role`
19. `Orr/1-Factions/Historical/Gnomes.md` — `Established Facts`
20. `Orr/0-Metaphysics/Magick.md` — `Terminology`

### H06 — How are souls sorted at Hades, and what can happen to souls that remain there?

Anchor positions (search rank / candidate position):
- `Orr/0-Metaphysics/Soul Cycle.md` — `Stages of the Cycle`: 1 / 1
- `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Judgment and administration`: 2 / 2

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Soul Cycle.md` — `Stages of the Cycle`
2. `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Judgment and administration`
3. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `What It Looks/Feels Like`
4. `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Overview`
5. `Orr/2-Locations/Orr/Achernar/Hades.md` — `Overview`
6. `Orr/1-Factions/Fey/Fey.md` — `Masks / Holo-worlds`
7. `Orr/1-Factions/--Peace.md` — `The Remaining Gap`
8. `Orr/Peace.md` — `The Remaining Gap`
9. `Orr/0-Metaphysics/Soul Cycle.md` — `Souls as Accreted Thought`
10. `Orr/0-Metaphysics/Aethernet.md` — `The Cosmic Cognitive Background`
11. `Orr/0-Metaphysics/Soul Cycle.md` — `Achernar’s Dual Nature`
12. `Orr/2-Locations/Orr/Achernar.md` — `Overview`
13. `Orr/0-Metaphysics/Gods.md` — `Categories of Gods in Orr`
14. `Orr/0-Metaphysics/Soul Cycle.md` — `Resurrection and Soul Retrieval`
15. `Orr/2-Locations/Orr/Achernar/Hades.md` — `Cultural Significance`
16. `Orr/1-Factions/Historical/Gnomes.md` — `Established Facts`
17. `Orr/3-Timeline/1 Primordial Wars.md` — `Consequences`
18. `Orr/2-Locations/Orr/Fornax/Abyssal.md` — `⛈️ Abyssal (Planet)`
19. `Orr/2-Locations/Orr/Achernar/Nyx.md` — `Environment & Position`
20. `Orr/0-Metaphysics/Soul Cycle.md` — `Luxons, Shadows, and Apparitions`

### U01 — Was The Trust corrupted by Dragon Sickness?

Descriptive only; no scored anchor set.

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/3-Timeline/216417 Theft of Cilvor.md` — `The Stolen Hoard`
2. `Orr/3-Timeline/216417 Trust Origin.md` — `The Founding Vision`
3. `Orr/3-Timeline/216417 Trust Origin.md` — `The Trust Transformed`
4. `Orr/1-Factions/Historical/Illithids.md` — `🌊 Illithid Origins`
5. `Orr/TODO.md` — `Article and continuity issues`
6. `Orr/1-Factions/Proto-Autognome.md` — `Factional Relevance (First Encounters)`
7. `Orr/1-Factions/Dohwar/The Trust.md` — `The Trust`
8. `Orr/1-Factions/Gith/Gith.md` — `Ships & Symbols`
9. `Orr/2-Locations/Orr/Achernar/The Infernal Process.md` — `Sentencing and administration`
10. `Orr/2-Locations/Orr/Achernar/The Abyssal Process.md` — `Role in the [[Soul Cycle]]`
11. `Orr/1-Factions/Historical/Illithids.md` — `Culture as Seen by Outsiders`
12. `Orr/1-Factions/Dohwar/Tiblip & Quill.md` — `Narrative` ~E8B74E19CAA8
13. `Orr/2-Locations/Orr/Kalausi/Cilvor.md` — `⚡ Cilvor`
14. `Orr/1-Factions/Gith/Captain Gloobis.md` — `Narrative` ~0052BDEE036D
15. `Orr/1-Factions/Historical/Gnomish Loop.md` — `Cultural Absence`
16. `Orr/3-Timeline/188000 Ancient Vega.md` — `The Twin Worlds of Vega`
17. `Orr/2-Locations/Orr/Fornax/Crucible.md` — `Overview`
18. `Orr/1-Factions/Historical/Illithids.md` — `The Illithid Hive Mind and Enthrallment`
19. `Orr/2-Locations/Orr/Hydor/Pluto.md` — `Environment`
20. `Orr/0-Metaphysics/Particle Physics.md` — `Massless Particles (Luxons)`

### U02 — Why is Orr so weird?

Descriptive only; no scored anchor set.

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Soul Cycle.md` — `Symmetries and Conservation`
2. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Overview`
3. `Orr/0-Metaphysics/Soul Cycle.md` — `The Closed Cosmological Loop`
4. `Orr/0-Metaphysics/Magick.md` — `What a “God” or “Patron” Is`
5. `Orr/TODO.md` — `Article and continuity issues`
6. `Orr/0-Metaphysics/Particle Physics.md` — `Massless Particles (Luxons)`
7. `Orr/0-Metaphysics/Soul Cycle.md` — `Stages of the Cycle`
8. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `1. Orr as a Closed Cosmological System`
9. `Orr/2-Locations/Orr.md` — `🌌 Orr (The Galaxy)`
10. `Orr/1-Factions/--Peace.md` — `Orr: Peace, Pharos, and the Shape of the Present Age`
11. `Orr/Peace.md` — `Orr: Peace, Pharos, and the Shape of the Present Age`
12. `Orr/0-Metaphysics/Non-Phenomena in Orr.md` — `🚫 Non-Phenomena in Orr`
13. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `The Far Reaches Beyond Orr (Exploratory Notes)`
14. `Orr/0-Metaphysics/Gods.md` — `Categories of Gods in Orr`
15. `Orr/2-Locations/Far Realms (location).md` — `Far Realms`
16. `Orr/3-Timeline/--The Orr Calendar.md` — `The Orr Calendar`
17. `Orr/2-Locations/Orr/Vega.md` — `Role in Orr`
18. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `3. Cognition Beyond Orr`
19. `Orr/1-Factions/Fey/Fey.md` — `Vega's Role in Orr`
20. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `2. Aether as Cognitive Medium`

### U03 — I thought Elementals came from the elemental planes, not Fornax?

Descriptive only; no scored anchor set.

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/2-Locations/Orr.md` — `Narrative`
2. `Orr/3-Timeline/1 Primordial Wars.md` — `Consequences`
3. `Orr/2-Locations/Orr/Fornax/Fornax World.md` — `Overview`
4. `Orr/3-Timeline/1 Primordial Wars.md` — `Overview`
5. `Orr/2-Locations/Orr/Fornax/Alembic.md` — `Overview`
6. `Orr/0-Metaphysics/Conservation of Matter and Energy.md` — `I. Intraplanar Symmetry`
7. `Orr/1-Factions/Afterlives/Luxonics.md` — `Origin`
8. `Orr/2-Locations/Orr/Fornax/Gargoyle Culture of Argil.md` — `Cultural Consequences`
9. `Orr/3-Timeline/0 Cosmic Taffy Pull.md` — `Consequences`
10. `Orr/2-Locations/-- System Map.md` — `(preamble)`
11. `Orr/2-Locations/Orr/Fornax/Crucible.md` — `Overview`
12. `Orr/3-Timeline/0 Cosmic Taffy Pull.md` — `Narrative Weight`
13. `Orr/3-Timeline/1 Primordial Wars.md` — `Causes of War`
14. `Orr/0-Metaphysics/Soul Cycle.md` — `The Closed Cosmological Loop`
15. `Orr/Peace.md` — `Role of the Elemental Alliance`
16. `Orr/2-Locations/Orr/Fornax/Argil.md` — `Environment`
17. `Orr/0-Metaphysics/Molecular Physics.md` — `Overview`
18. `Orr/1-Factions/Elemental Alliance/The Allied Coalition of Sages.md` — `Overview`
19. `Orr/2-Locations/Orr/Deep Space/Limbo.md` — `Narrative`
20. `Orr/3-Timeline/--The Orr Calendar.md` — `**Eras and “Deep Time”**`

### U04 — Fire isn't an element.

Descriptive only; no scored anchor set.

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/3-Timeline/--The Orr Calendar.md` — `**Eras and “Deep Time”**`
2. `Orr/0-Metaphysics/Molecular Physics.md` — `Sample Molecular Sequences` ~9E97D55461AE
3. `Orr/3-Timeline/0 Cosmic Taffy Pull.md` — `Consequences`
4. `Orr/1-Factions/Elemental Alliance/The Rune-Sloop.md` — `Narrative` ~BC1261C50F29
5. `Orr/0-Metaphysics/Planes/Material Plane.md` — `Mortal Experience`
6. `Orr/3-Timeline/1 Primordial Wars.md` — `Overview`
7. `Orr/0-Metaphysics/Particle Physics.md` — `Massive Particles (Atoms)`
8. `Orr/3-Timeline/--The Orr Calendar.md` — `**What Players Need to Remember**`
9. `Orr/3-Timeline/--The Orr Calendar.md` — `**Everyday Year Notation**`
10. `Orr/1-Factions/Gith/Gith.md` — `Githzerai`
11. `Orr/0-Metaphysics/Interstellar Travel.md` — `Fuel Economics & Usage Tiers`
12. `Orr/0-Metaphysics/Luxon Field.md` — `Aether-First Traditions (Academic-Attuned Practice)`
13. `Orr/2-Locations/-- System Map.md` — `(preamble)`
14. `Orr/3-Timeline/216417 Trust Origin.md` — `The Founding Vision`
15. `Orr/2-Locations/Orr/Fornax/Elemental Academy.md` — `🎓 Elemental Academy`
16. `Orr/1-Factions/Afterlives/Luxonics.md` — `Angels (Photon Elementals)`
17. `Orr/Peace.md` — `Role of the Elemental Alliance`
18. `Orr/1-Factions/Afterlives/Luxonics.md` — `Devils (Skoton Elementals)`
19. `Orr/0-Metaphysics/Field Phenomena.md` — `Fields: Lightning & Magnetism`
20. `Orr/3-Timeline/1 Primordial Wars.md` — `Consequences`

### U05 — What is the molecular structure of Water?

Descriptive only; no scored anchor set.

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Molecular Physics.md` — `Sample Molecular Sequences` ~9E97D55461AE
2. `Orr/0-Metaphysics/Molecular Physics.md` — `Sample Molecular Sequences` ~DBC5561DE694
3. `Orr/0-Metaphysics/Molecular Physics.md` — `Overview`
4. `Orr/3-Timeline/0 Cosmic Taffy Pull.md` — `Consequences`
5. `Orr/0-Metaphysics/Particle Physics.md` — `Massive Particles (Atoms)`
6. `Orr/0-Metaphysics/Molecular Physics.md` — `Mortal Chemistry`
7. `Orr/0-Metaphysics/Molecular Physics.md` — `Symbol Glossary`
8. `Orr/0-Metaphysics/Molecular Physics.md` — `Moral Chemistry`
9. `Orr/0-Metaphysics/Molecular Physics.md` — `🧬 Molecular Physics`
10. `Orr/0-Metaphysics/Molecular Physics.md` — `Holy Molecules (Light-Fused)`
11. `Orr/0-Metaphysics/Molecular Physics.md` — `Scientific Use`
12. `Orr/2-Locations/Orr/Hydor/Annulaqua.md` — `💧 Annulaqua (Water Ring)`
13. `Orr/0-Metaphysics/Particle Physics.md` — `Symbol Glossary`
14. `Orr/2-Locations/Orr/Fornax/Gargoyle Culture of Argil.md` — `Overview`
15. `Orr/2-Locations/Orr/Hydor/Hydor Star.md` — `Hydor Star`
16. `Orr/2-Locations/Orr/Fornax/Abyssal.md` — `⛈️ Abyssal (Planet)`
17. `Orr/0-Metaphysics/Planes/Material Plane.md` — `Mortal Experience`
18. `Orr/2-Locations/Orr/Fornax/Argil.md` — `Overview`
19. `Orr/0-Metaphysics/Particle Physics.md` — `Overview`
20. `Orr/0-Metaphysics/Soul Cycle.md` — `Overview`

### U06 — Can I breathe in space?

Descriptive only; no scored anchor set.

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/0-Metaphysics/Conservation of Matter and Energy.md` — `I. Intraplanar Symmetry`
2. `Orr/2-Locations/Orr/Deep Space.md` — `Narrative`
3. `Orr/2-Locations/Orr/Fornax/Abyssal.md` — `⛈️ Abyssal (Planet)`
4. `Orr/1-Factions/--Peace.md` — `Emergent Principle`
5. `Orr/Peace.md` — `Emergent Principle`
6. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Mortal Experience`
7. `Orr/0-Metaphysics/Magick.md` — `Overview`
8. `Orr/0-Metaphysics/Planes/Astral Plane.md` — `Shared Dreamspaces`
9. `Orr/0-Metaphysics/Planes/Ethereal Plane.md` — `Overview`
10. `Orr/0-Metaphysics/Interstellar Travel.md` — `Fuel & Life Support — Aether vs Phlogiston`
11. `Orr/2-Locations/Orr/Vega.md` — `Overview` ~1C9FE05E92F3
12. `Orr/2-Locations/Orr/Deep Space/Limbo.md` — `Narrative`
13. `Orr/1-Factions/Gith/Captain Gloobis.md` — `Narrative` ~0052BDEE036D
14. `Orr/1-Factions/Dohwar/The Trust.md` — `In Space`
15. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `In Space`
16. `Orr/2-Locations/Orr/Deep Space.md` — `🌌 Deep Space`
17. `Orr/0-Metaphysics/Gods.md` — `3. Ancient Natural Beings`
18. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `2. Aether as Cognitive Medium`
19. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `6. Dendar (Interpretive Model)`
20. `Orr/2-Locations/Orr/Vega/Oorc Cloud/Outer Oorc Cloud.md` — `Settlements`

### U07 — Who are the yuan-ti?

Descriptive only; no scored anchor set.

Returned 3 search hits; candidate search ranks: 1, 2, 3.

1. `Orr/2-Locations/Orr/Deep Space/Far Realms.md` — `7. Theology Without Agency`
2. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Overview`
3. `Orr/1-Factions/Dohwar/Common Dohwar.md` — `Default Shopkeep / Officer`

### V01 — will Vlaakith go to Heaven?

Descriptive only; no scored anchor set.

Returned 50 search hits; candidate search ranks: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20.

1. `Orr/1-Factions/Independent Crews/Miscellaneous.md` — `Crystal Elevator`
2. `Orr/2-Locations/Orr/Achernar/Hades.md` — `Narrative Weight`
3. `Orr/3-Timeline/215543 Gith Revolt.md` — `Vlaakith, the Favored Pet`
4. `Orr/1-Factions/Historical/Gnomes.md` — `Legacy`
5. `Orr/2-Locations/Orr/Achernar/Vlaakith's Nyx Operation.md` — `Vlaakith's Nyx Operation`
6. `Orr/0-Metaphysics/Soul Cycle.md` — `Stages of the Cycle`
7. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Overview`
8. `Orr/2-Locations/Orr/Achernar/Vlaakith's Nyx Operation.md` — `Role in the [[Soul Cycle]]`
9. `Orr/2-Locations/Orr/Achernar/Nyx.md` — `Overview`
10. `Orr/2-Locations/Orr/Achernar/Heaven.md` — `✨ Heaven`
11. `Orr/3-Timeline/215543 Gith Revolt.md` — `Apotheosis and Revolt`
12. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Judgment and administration`
13. `Orr/2-Locations/Orr/Achernar/The Hadean Process.md` — `Cultural significance`
14. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Cultural significance`
15. `Orr/1-Factions/Independent Crews/Trip & Hansel.md` — `🧭 Trip & Hansel`
16. `Orr/2-Locations/Orr/Achernar/Heaven.md` — `Cultural Significance`
17. `Orr/2-Locations/Orr/Achernar/Vlaakith's Nyx Operation.md` — `Overview`
18. `Orr/1-Factions/Fey/The Glimmering Jaunt 1.md` — `Named Members`
19. `Orr/2-Locations/Orr/Achernar/The Heavenly Process.md` — `Narrative weight`
20. `Orr/1-Factions/Gith/Captain Gloobis.md` — `Narrative` ~BAD936B6A993

## Interpretation and limitations

- R14 is the sole R top-20 all-anchor miss: its two Aethernet sections rank 29 and 45, while the glossary is present. This leaves the documented source tension underrepresented. R08 promotes ranks 35 and 37 and drops ranks 19 and 20; H03 promotes rank 26 and drops rank 20. These promotions did not change aggregate exact-anchor coverage. U07 returns only three hits; no conclusion about corpus-wide absence follows.
- Single-anchor successes and topic-specific headings show the lexical index can retrieve direct named evidence; multi-section synthesis is harder because all required sections must survive the cutoff. Compare the aggregate all-anchor rates with per-anchor recall, and inspect the individual cases rather than treating labels as universal gold.
- Candidate promotion can add a search result ranked below 20 and displace a top-20 hit; candidate presence therefore must not be conflated with top-20 recall, nor with a model choosing that item. Duplicate headings are explicitly disambiguated in the lists. Aliases are metadata rather than body sections.
- U01–U07 and V01 are exploratory, descriptive observations only; no automatic relevance, truth, safety, or answerability score is asserted. Scores above do not assess whether excerpts, article introductions, or selected evidence would support a final answer. Some relevant alternatives may be unlabelled, and exact headings may not be sufficient by themselves. No independence or generalization claim is supported by these historically authored fixtures.
- Per-query exceptions are recorded in place. No case failure is hidden by a successful aggregate. Source text never leaves the local machine through a provider call in this evaluation; only paths, headings, labels, ranks, and cryptographic identifiers are included here.
