# Shared query set and evaluation guidance

Use the same [30 queries](queries.json) for any of the evaluations below. The
IDs preserve their earlier provenance (R, H, U and V); they do not restrict a
query to a particular test. All have been inspected during development, so
none is an independent holdout. Add independently authored and reviewed cases
before making generalization claims.

The [2026-12-10 offline run](retrieval-2026-12-10.md) records lexical and
candidate results for all 30 against one local package.

The JSON also retains some historical candidate anchors, answer criteria and
user context. These are advisory notes, not search terms, model instructions,
exhaustive evidence or established ground truth. The earlier
[R-case evidence review](retrieval-evaluation.md) provides additional
candidate anchors. Recheck qualifications, alternative support and the current
package before evaluating. For the U cases, the more detailed branch review is
available with:

```powershell
git show search-experiments:docs/search-experiments/user-question-evidence-review.md
```

In particular, U01 distinguishes the user's intended answer from what supplied
prose establishes; an inference must not silently become a factual claim. The
query set, notes and captured output contain setting details; handle them as
potentially sensitive.

## 1. Retrieval

Evaluate the available search candidates without a model. Record the corpus
snapshot, package, configuration and cutoff. Inspect relevant and displaced
passages, alternatives, ambiguity and distractors. Anchors are candidate
support, not the only acceptable results; no result is not proof of absence.

For example, compile a package at a **new** path and inspect a query:

```powershell
dotnet run --project src/Scryer -- --compile-vault Contents <new-package.sqlite>
dotnet run --project src/Scryer -- --inspect-sqlite <new-package.sqlite> "<question>"
```

This command reports lexical search, not the subsequent two-stage candidate
assembly or selection.

## 2. Candidate selection

For the same questions, record the offered candidates and selected sections,
including any introductory context. Compare selection against the *offered*
material separately from retrieval: note missing complementary evidence,
unnecessary selections and empty selections. When comparing selection methods,
hold the candidate pool and presentation constant where possible. A selected
passage or valid handle does not establish that the resulting answer is correct.

Selection via a live provider transmits candidate text and metadata, including
potentially sensitive material. Obtain explicit user authorization for provider
requests and paid usage; no live test is implied by this guide.

## 3. Generated answers

Review an answer against the evidence actually supplied, independently of
retrieval and selection. Check support, qualifications, uncertainty, scope,
contradictions and faithful transcription. Inspect rejected responses and
provider failures separately from accepted entries; validation and the model's
sufficiency judgment do not prove grounding. For speculative responses,
evaluate whether inference remains visibly distinct from sourced claims.

Live synthesis also requires explicit user authorization. Record provider,
model, configuration, evidence and relevant session conditions without sharing
secrets or unreviewed setting content.
