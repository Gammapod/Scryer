# User-authored questions: first offline retrieval

## Setup

The seven questions in [`user-questions-2026-12-09.json`](user-questions-2026-12-09.json) were supplied by the user before testing their search results. The user's comments about expected answers are preserved as context, **not** used as machine-scored gold labels or passed into search. These questions have now been inspected and should no longer be treated as untouched holdout data.

On 2026-12-09, a new v5 SQLite package was compiled from the local `Contents` tree at repository HEAD `60da10d507f95a60943218b96277cea280c1069c`. Package SHA-256: `6a0e2ca1feae75146174225ea166295690749279b25d499929f0165ac99edcf8`; 168 Markdown files, 578 sections, 42 warnings. The local tree includes the previously added, Git-ignored authorship guidance, so HEAD alone does not identify the snapshot. Section IDs below are meaningful **only within this package**.

The experiment compared production lexical rankings with the offline title/section hierarchy prototype, each with and without the empty-parent substitution. Three-section packages were inspected. No provider calls or generated answers were made; no user question has yet been assigned reviewed essential sections or scored for answer quality. Search candidates can contain author-facing material and are not access-controlled.

## Production lexical top three

| ID | Question | Ranked sections, in order |
| --- | --- | --- |
| U01 | Was The Trust corrupted by Dragon Sickness? | Theft of Cilvor / `The Stolen Hoard` (548); Trust Origin / `The Founding Vision` (551); Trust Origin / `The Trust Transformed` (552) |
| U02 | Why is Orr so weird? | Soul Cycle / `Symmetries and Conservation` (89); Common Dohwar / `Overview` (142); Soul Cycle / `The Closed Cosmological Loop` (105) |
| U03 | I thought Elementals came from the elemental planes, not Fornax? | Orr / `Narrative` (288); Primordial Wars / `Consequences` (523); Fornax World / `Overview` (416) |
| U04 | Fire isn't an element. | Orr Calendar / `Eras and “Deep Time”` (514); Molecular Physics / first `Sample Molecular Sequences` (51); Cosmic Taffy Pull / `Consequences` (518) |
| U05 | What is the molecular structure of Water? | Molecular Physics / first `Sample Molecular Sequences` (51); Molecular Physics / second `Sample Molecular Sequences` (55); Molecular Physics / `Overview` (48) |
| U06 | Can I breathe in space? | Conservation of Matter and Energy / `I. Intraplanar Symmetry` (9); Deep Space / `Narrative` (362); Abyssal / `⛈️ Abyssal (Planet)` (396) |
| U07 | Who are the yuan-ti? | Far Realms / `7. Theology Without Agency` (371); Common Dohwar / `Overview` (142); Common Dohwar / `Default Shopkeep / Officer` (152) |

These are retrieval results, not judgments that the sections fully answer or are irrelevant to each question.

## Initial observations to review

- **U01:** The lexical top three include the theft, the Trust's founding, and its later transformation. Those are promising for examining the user's proposed connection, but a factual scry should distinguish the cited facts from an inference about causation. The hierarchy prototype instead promoted the Trust's main article and displaced `The Trust Transformed`.
- **U02:** The inquiry is broad and underspecified. The lexical results include metaphysical passages, but whether these yield a helpful newcomer answer needs human review; no single required answer is assumed.
- **U03:** Lexical search returned the **Fornax World** overview, which describes a world and elemental origins. The hierarchy instead promoted the **Fornax system** overview and displaced that world section. An exact name match can therefore identify a related but less useful subject; the relationship between world and system needs qualification.
- **U04–U05:** Particle Physics / `Massive Particles (Atoms)` describes Orr's fire and water atoms. It ranked seventh for U04 and fifth for U05, outside the lexical top three. Whether it and the molecular examples answer each question should be reviewed separately.
- **U05 section identity:** Molecular Physics has *two different* sections named `Sample Molecular Sequences`. Section 51 contains the ocean-water example; section 55 contains holy water among other examples. The initial experiment harness mistakenly treated path plus heading as a unique identity; this run uses actual package-local section IDs and preserves both. The original seed/check aggregate tables were rerun against the original snapshot and did not change, although individual selections can differ. See the [heading-probe correction](empty-parent-heading-probe.md).
- **U06:** Astral Plane / `Mortal Experience`, which describes breathing in the Astral, ranked sixth lexically. It was not in the top three. The distinction among planes, including any limits of what the corpus establishes about breathing in each, requires review.
- **U07:** The Far Realms section was the top result. A case-insensitive local search for the spelling pattern `yuan.?ti` found one occurrence in the vault, concerning worship and Dendar; this narrow text check does not prove every variant or relevant source is absent. The correct user-visible behavior should reflect what is actually established rather than inventing a setting history.

## Next review

For each question, independently review plausible support and counterexamples, identify acceptable alternative passages, and distinguish direct evidence, contextual interpretation, and speculation. Then compare candidate coverage at a fixed evidence budget before testing end-to-end responses. Open-ended and locally unsupported cases need tailored criteria rather than a single “correct article” label.

The raw result files were written under the local OpenCode temporary directory (`user-eval-search-v2-20261209.jsonl` and `user-eval-headings-v2-20261209.json`); they are not a durable benchmark archive. The fixed questions and this summary are retained here.
