# Query-aware graph retrieval probe

## Question and scope

This offline experiment examines the actual neighborhood of “will Vlaakith go to Heaven?” and compares bounded entity and graph expansion with current lexical search. It does **not** change interactive Scryer, make provider calls, generate answers, or establish that a graph path proves a claim.

Run on 2026-12-08 against a fresh v5 package compiled from the local `Contents` tree at repository HEAD `60da10d507f95a60943218b96277cea280c1069c`. The package SHA-256 was `C7BE4CE54D3CAD084D54D1E54C5DF4E32A03AF9859B9724303100B8CEDB32931`: 168 Markdown files, 577 sections, and 42 compiler warnings. This is the same package hash as the earlier [lexical baseline](retrieval-baseline.md). Unresolved and ambiguous links are absent from the graph.

## Vlaakith and Heaven in this graph

- There is no article titled simply “Vlaakith” in this package. The article `Vlaakith's Nyx Operation.md` concerns her operation, not a person node. An exact title/alias matcher finds **Heaven**, not Vlaakith, in the query.
- Heaven has an authored semantic edge `Heaven → located_in → Celestia`, citing `Heaven.md` / `Overview`. No authored semantic relationship incident on the Nyx Operation article was found.
- Wiki links connect `Vlaakith's Nyx Operation.md` / `Role in the [[Soul Cycle]]` to Achernar, and `Heaven.md` / `Overview` also links to Achernar. Viewed as an undirected navigation graph, this forms a two-link route via Achernar. Both links point **toward** Achernar; neither states Vlaakith will go to Heaven.
- Heaven's overview links to `The Heavenly Process`; the Nyx Operation's soul-cycle section links to `Soul Cycle`. Those connections suggest useful research directions, but reading the linked source prose and interpreting it remains necessary.

Relevant prose illustrates why several topics matter. `215543 Gith Revolt.md` / `Apotheosis and Revolt` states that Vlaakith became a lich; `Heaven.md` / `Overview` describes Heaven; and `Soul Cycle.md` / `Stages of the Cycle` describes ordinary soul routing. These passages do **not**, by themselves, establish what happens to Vlaakith or settle whether she will go to Heaven. Do not infer an answer from the route or from an assumption that ordinary soul rules apply unchanged to her.

## Procedure

The companion disposable prototype in `scripts/GraphRetrievalExperiment/` runs the **existing Scryer search** for all 16 [seed questions](retrieval-evaluation.md) plus the Vlaakith question. It compares four 20-section candidate sets:

1. **Lexical:** the current top 20 sections.
2. **Entity only:** preserve lexical top 10; add a substantive overview (or longest section if no substantive overview exists) of exact whole-title or authored-alias matches; fill remaining slots lexically.
3. **Entity + semantic:** additionally consider cited, heading-specific source sections of authored semantic relationships incident on seed articles.
4. **Entity + semantic + wiki:** additionally consider the source section and target section/overview for wiki links incident on seed articles, in either direction.

Seed articles are exact whole-title/alias matches plus articles from the top three lexical sections, deduplicated and capped at six. All matching titles/aliases are retained before that cap rather than declaring a name unique. Graph candidates are ranked by a small heuristic favoring links between seeds and overlap of meaningful inquiry terms with section headings and text; existing lexical presence and stable section order break ties. The lexical top 10 are always retained, up to 10 expansion candidates are added, and any unused slots are filled lexically. The same heuristic applies across cases; it does not use the gold labels.

The two graph types are navigation clues, not independently sufficient factual evidence. Wiki links are structurally weaker than authored semantic relationships: a link shows that a section points to another article, not the nature of their relationship. This prototype considers **one hop**, not arbitrary paths, and does not use LLM selection, embeddings, predicate semantics, or semantic reranking.

## Results at a 20-section candidate budget

Exact labeled body-section coverage on the 16 existing, non-held-out seed cases:

| Candidate strategy | Labeled sections found | Cases with all labeled body sections |
| --- | ---: | ---: |
| Lexical top 20 | 26/28 | 15/16 |
| Entity only | 27/28 | 15/16 |
| Entity + semantic | 27/28 | 15/16 |
| Entity + semantic + wiki | 28/28 | 16/16 |

The labels and limitations are the same as the earlier baseline: frontmatter aliases are not counted as body sections, alternative supporting passages are not credited, and exact anchor recall is not answer quality. The section budget does not equalize token count or establish that 20 sections fit a synthesis request. The experiment preserves the lexical top 10, so it **does not change top-three results** or demonstrate improvement for the present `--one-call` mode.

### Where the changes came from

- **R14 (Dream Realm and Aethernet):** lexical top 20 contained the glossary but neither labeled Aethernet section. Entity matching added Aethernet / `Overview` at position 11. Adding semantic relationships did not recover the other section. Wiki expansion added `Overview` at position 13 and `The Cosmic Cognitive Background` at position 15. The latter is a source section with links to `Magick` and `Soul Cycle`; this is a useful retrieval lead, not proof that the graph understood the distinction. These two recovered sections account for the entire net gain in the aggregate table.
- **V01 (Vlaakith and Heaven):** lexical top three remained the unrelated Crystal Elevator, Hades narrative weight, and Vlaakith's early history. Exact entity matching added Heaven / `Overview` at position 11, replacing the otherwise empty title heading as an additional candidate. Semantic expansion added Gith Revolt / `Apotheosis and Revolt`, which identifies Vlaakith as a lich, at position 11; Heaven / `Overview` was position 12. Both were outside the preserved top 10 but within the 20-candidate set. Soul Cycle / `Stages of the Cycle` was already lexical position 6. Adding wiki links placed the revolt section at 11 and Heaven overview at 13; it did not improve the first three.
- **R07 (stolen hoard and Trust):** the semantic expansion also brought in Gith-revolt-related material because an unrelated Gith section was among the lexical top three seeds. Wiki expansion brought in an `Orr/TODO.md` section. These are concrete examples of how a noisy seed can produce more noise and expose author-facing material.

There was no net labeled-anchor loss across this particular 16-case set, but candidate sets did replace other lexical results, and those displaced results were not exhaustively reviewed for relevance. No precision, disclosure safety, answer quality, token cost, or latency was measured. The improvement is one case on a small set used during development, not evidence of generalization.

## Reproduction

Create a fresh package at a new path using `--compile-vault` (the compiler refuses to overwrite an existing package). From the repository root:

```powershell
dotnet run --project scripts/GraphRetrievalExperiment -- <package.sqlite> docs/search-experiments/retrieval-evaluation.md | Set-Content -Encoding utf8 <search.jsonl>
python scripts/GraphRetrievalExperiment/analyze.py <package.sqlite> <search.jsonl> docs/search-experiments/retrieval-evaluation.md | Set-Content -Encoding utf8 <results.json>
```

The exporter calls the production search directly; the Python analyzer reads only the package and exported rankings. It asserts that the 28 labeled body sections exist in the package. Results expose questions, article paths and headings; do not treat them as an access-controlled output.

## Next experiment

Measure whether a **smaller, query-aware evidence selection** can promote useful entity and graph candidates into an actual three-section or fixed-token synthesis budget, while checking distractors and author-facing material. Test on new held-out questions and compare against simpler alternatives such as entity-overview inclusion and lexical query cleanup. Only then would it be reasonable to consider changing live retrieval.
