# Offline retrieval baseline

## Run

- Evaluation set: [`retrieval-evaluation.md`](retrieval-evaluation.md), 16 seed questions.
- Run date: 2026-12-08. Repository HEAD: `4ad16a47abfc547dc5ff2bd8e8a2d2253e337c5b`; the evaluation document was untracked. The package was built from the local `Contents` tree, not from a checked-out revision.
- Fresh package: `dotnet run --project src/Scryer -- --compile-vault Contents <new-package-path>`. SHA-256: `C7BE4CE54D3CAD084D54D1E54C5DF4E32A03AF9859B9724303100B8CEDB32931`. It contained 168 Markdown files and 577 sections; compilation produced 42 warnings, including unresolved and ambiguous links. The hash identifies this run's package but does not preserve it.
- Search: `dotnet src/Scryer/bin/Debug/net10.0/Scryer.dll --inspect-sqlite <package-path> "<question>"` for each question, using .NET SDK 10.0.300. This invokes the existing ranked search, returning at most 50 sections. No provider calls, selection, graph walk, or answer generation were performed.

## Results

These are **exact labeled section matches**, not a judgment of whether all answer criteria could be satisfied. Count each named body section separately, even when several appear on one evidence bullet. The two frontmatter alias anchors in R01 and R09 are excluded from the denominator: search returns body sections, not frontmatter as evidence. The R14 glossary's unheaded body is matched to `(preamble)`. No equivalent passages were credited, and optional anchors were not scored.

| Cutoff | Labeled sections found | Cases with all labeled body sections |
| --- | ---: | ---: |
| Top 3 | 23/28 | 12/16 |
| Top 20 | 26/28 | 15/16 |
| Top 50 | 28/28 | 16/16 |

Ranks below are in the order the essential body sections appear in the evaluation set. A rank identifies a search result, not what the model ultimately reads. In particular, the current starting selector sees at most 20 labels and chooses at most three sections; top-20 coverage is therefore **candidate availability**, not evidence delivered to the composer.

| Case | Essential body-section ranks | Note |
| --- | --- | --- |
| R01 | 1 | Frontmatter alias not scored. |
| R02 | 2 | |
| R03 | 1, 2 | |
| R04 | 1 | |
| R05 | 3, 2, 1 | Three sections fill the entire starting selection budget. |
| R06 | 1, 2 | |
| R07 | 2, 1, 5 | One supporting section falls outside the top three. |
| R08 | 2, 1 | |
| R09 | 2, 1 | Frontmatter alias not scored. |
| R10 | 1 | |
| R11 | 1 | |
| R12 | 2 | |
| R13 | 10, 1 | One supporting section falls outside the top three. |
| R14 | 1, 29, 45 | Both labeled Aethernet sections fall outside the selector's top 20. |
| R15 | 1 | The anchor only establishes local insufficiency; it does not establish that the answer is absent from the vault. |
| R16 | 13, 1 | One supporting section falls outside the top three. |

## Interpretation and limits

On this small, non-held-out set, existing lexical search places the labeled evidence surprisingly well. A top-three deterministic baseline would nevertheless miss at least one labeled body section in four cases; increasing the candidate pool to 20 resolves three of those exact-label misses, but does not establish that a selector would choose the right evidence. R14 is a concrete candidate-generation or ranking problem: the glossary is first, while the two sections labeled for the distinction are outside the current selection window.

These numbers are not answer-quality scores or estimates of general performance. Other returned passages might independently satisfy a criterion, and retrieving every labeled section does not guarantee a grounded answer. In particular, aliases in frontmatter can assist search without being supplied to synthesis; the two alias cases need separate identification and evidence checks. No precision, token budget, latency, selector behavior, graph expansion, or synthesis quality was measured. The corpus includes author-facing material and has no demonstrated access filter; these results are not a disclosure-safety assessment.

The next useful comparison is a one-call synthesis experiment with a fixed evidence budget, alongside an offline candidate-expansion experiment for cases such as R14. Review alternative supporting passages and preserve a separate held-out set before drawing general conclusions.
