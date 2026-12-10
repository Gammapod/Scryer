# Local MiniLM reranker: initial retrieval smoke

## Setup

After integration, the seven previously inspected
[user-authored questions](user-questions-2026-12-09.json) were searched locally
against the same frozen v5 package as the
[BM25 probe](bm25-field-weights-2026-12-09.md), SHA-256
`6a0e2ca1feae75146174225ea166295690749279b25d499929f0165ac99edcf8`.
No vault content was sent to a provider, and no answers were generated.

The actual C# `RerankedKnowledgeSearch` and `MiniLmReranker` were used with
the public `cross-encoder/ms-marco-MiniLM-L6-v2` ONNX model and vocabulary.
SHA-256: model
`5d3e70fd0c9ff14b9b5169a51e957b7a9c74897afd0a35ce4bd318150c1d4d4a`,
vocabulary
`07eced375cec144d27c900241f3e339478dec958f92fddbc551f295c992038a3`.
Scores use title, heading, and leading section text, with the adapter's
character and token limits. Each run starts with the lexical top 20, or all
hits if fewer; the reranker does not search beyond those. These are top-three
retrieval inspections, **not** a comparison of final two-call candidate
assembly, provider selection, or generated answers.

## Observations

- **U01, Trust:** lexical top three included the reviewed theft, founding and
  transformation sections. Reranked top three retained the theft section but
  displaced the other two with a TODO section and another faction section.
  This is a concrete regression against the earlier reviewed evidence anchors;
  ranking author-facing material also highlights the absence of an access filter.
- **U03, elementals:** the reranked top three included Fornax World / Overview
  and both Primordial Wars / Overview and / Consequences. The lexical top
  three included Fornax World / Overview and Primordial Wars / Consequences,
  but not the latter overview. The retrieved passages still require contextual
  interpretation and do not establish answer quality.
- **U04, fire:** reranking promoted Particle Physics / Massive Particles
  (Atoms) into the top three; it was outside the lexical top three and was
  previously identified as potentially useful.
- **U06, breathing:** the reranked top three did not include Astral Plane /
  Mortal Experience, which was lexically ranked sixth and reviewed as relevant
  to Astral breathing. Promoting space-themed sections is not equivalent to
  selecting this qualification.
- **U05 and U07:** the same three sections remained in the top three. This
  does not mean that they provide a complete or qualified answer.

The seven scoring runs, after model initialization, took approximately
0.15–1.54 seconds each, including SQLite search. U07 had only three hits; the
other inquiries had 20. These single-run measurements are machine- and
sequence-length-dependent, exclude startup and synthesis, and do not establish
typical latency or memory use.

## Assessment

This is mixed initial evidence, not a general evaluation: reranking promoted
useful passages in some cases and displaced important evidence in another.
Keep it opt-in. A broader paired review should measure complementarity,
distractors and qualifications as well as exact labeled-section coverage; also
evaluate how the changed rankings affect `--two-call` candidate assembly.
The model's relevance score is not an access decision or a factual claim.
