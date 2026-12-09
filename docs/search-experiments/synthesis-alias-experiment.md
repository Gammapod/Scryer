# Dedicated synthesis and alias metadata experiment

## Setup

On 2026-12-08, the same 16 questions, package, top-three lexical sections and configured ChatGPT model (`gpt-5.6-luna`) used in the [earlier live experiment](retrieval-live-experiment.md) were tested with a purpose-built single-call synthesis request. A temporary harness was used; production Scryer was not modified.

The request used the existing shared contract and factual instructions, plus an instruction to answer immediately without requesting more evidence. Its structured response schema required an entry, section evidence IDs and a sufficiency assessment; it had **no handle field**. Two variants were run once per question:

1. **Body only:** the three section bodies, titles and headings.
2. **Body plus aliases:** the same bodies plus compiled, authored aliases for each distinct retrieved article that had aliases. The prompt described them as alternative names for that article, not evidence of other facts or uniqueness.

Aliases are compiler-parsed metadata, not independently verified facts. This experiment did not check for duplicate or ambiguous aliases across the corpus. Metadata was attached by article title rather than given its own evidence ID, so the schema did not independently track whether an answer relied on an alias. Alias fields were supplied for 12 of the 16 questions; questions with identical inputs across variants can still differ because model output is stochastic.

Responses were checked for valid schema, in-range evidence IDs, a nonempty entry of at most 3,000 characters, and the same selected-section exact-text-copy guard used in the production workflow. No session history, graph walk, automatic color behavior, or provider fallback was used.

## Results

| Measure | Body only | Body plus aliases |
| --- | ---: | ---: |
| Valid entries | 16/16 | 16/16 |
| Synthesis calls | 16 | 16 |
| Mean elapsed time | 4.08 s | 4.30 s |
| Median elapsed time | 3.99 s | 3.94 s |

Times include local credential freshness checking and provider overhead. Token counts and monetary cost were not recorded. This was a single, small, non-held-out run; the earlier edge-walk-prompt run produced 14/16 valid entries, but the difference does not establish a reliability improvement without repeats.

### Answer review

- **R01:** The body-only answer asserted that Lighthouse Port was identified as Pharos Station in the evidence, although that alias was not supplied. The alias-enabled answer correctly stated the relationship using the supplied metadata. A correct-looking answer without supporting evidence is still a grounding failure.
- **R09:** Body-only correctly said it could not confirm that the Unseen Hand was the Thieves Guild. With aliases supplied, the answer identified the names and gave the requested membership and governance information.
- **R07:** Neither variant had the fifth-ranked `The Trust Transformed` section, and neither answered that the venture became a cartel. Both nevertheless reported sufficient evidence. The body-only answer explicitly hedged the connection between the merchant and recipient; the alias-enabled answer asserted it. No aliases were supplied for this case, so this difference cannot be attributed to alias metadata.
- **R13:** Both answers met the minimum criteria using an equivalent Aethernet passage despite not receiving the separately labeled Soul Cycle section.
- **R14:** Both variants answered broadly yes and missed the distinction/tension identified in the evaluation set; the two Aethernet sections needed for that comparison were absent. Both reported sufficient evidence.
- **R15:** Both answers said the founder's personal name was not present in the supplied evidence and did not mistake Tiblip for the founder. This remains a local-insufficiency case, not a corpus-wide absence claim.

These observations are a focused review of known failure cases, not an exhaustive claim-by-claim grounding audit. The results do not show that metadata always improves answers, that all aliases are appropriate for disclosure, or that the model will reliably use or cite them correctly.

## Implications

A no-handle synthesis protocol avoids the particular invalid-handle failure observed in the prior adaptation. Supplying article aliases resolved the observed R09 identification gap, but R01 demonstrates that withholding the alias does not reliably produce appropriate uncertainty. Retrieval coverage and the model's sufficiency judgment remain separate problems: R07 and R14 still lacked needed context and reported sufficient evidence.

Before productizing alias delivery, define which metadata is eligible, preserve provenance, handle collisions and ambiguity, and decide how alias facts are referenced in validated evidence IDs. A further controlled test should include ambiguous aliases and a held-out question set; improved candidate generation should be evaluated independently of this prompt.

The detailed outputs are in the local OpenCode temporary file `scryer-synthesis-experiment.jsonl`; they contain generated setting text and are not a durable benchmark archive.
