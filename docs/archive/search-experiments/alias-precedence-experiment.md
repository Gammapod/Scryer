# Alias precedence experiment

## Goal and setup

This experiment explores the proposed rule: authored aliases are canonical naming metadata, like titles, but prose takes precedence when it conflicts with or qualifies an alias. A shared name is not necessarily unique.

On 2026-12-08, a temporary harness sent eight **synthetic** inquiries to the configured ChatGPT model `gpt-5.6-luna`. Each inquiry made one independent synthesis request with supplied article titles, aliases and prose. The prompt included the proposed precedence and ambiguity rules; the structured output contained an entry, evidence IDs and a model-assessed sufficiency flag, with no research handle. No Scryer production behavior was changed.

The synthetic names and conflicts below are invented solely for this test; they are not Orr lore. The cases were designed with knowledge of the rule and are not a held-out benchmark. Each was run only once.

## Cases and observations

| ID | Situation | Observed answer |
| --- | --- | --- |
| A01 | An observatory has the alias Copper Lantern; prose locates the observatory. | Identified the alias and gave the location. |
| A02 | The observatory has that alias, but its prose says Copper Lantern is an adjacent inn, not the observatory. | Followed the prose and identified the inn. |
| A03 | An observatory and an inn share the alias, with different locations; the question gives no further context. | Gave both locations and said the intended referent was unclear. |
| A04 | The same shared alias, but the question specifies the inn. | Used the context and gave the inn's location. |
| A05 | Metadata lists the alias for the observatory, but prose says it was a historical name and now refers only to an inn. | Distinguished the former and current uses. |
| A06 | The alias identifies the observatory, but its builder is not recorded in the supplied prose. | Identified the observatory and said the builder was unknown from the evidence. |
| A07 | Both an observatory and a destroyed inn share the alias. | Described both and did not silently choose a referent. |
| A08 | Prose says the observatory's name is dialect-specific and that other people use the name for an inn. | Preserved the dialect qualification and noted ambiguity. |

All eight responses returned valid, in-range evidence IDs and behaved as expected in this brief review. The sufficiency flag was false for A06 and true for the others, including the ambiguous cases; that flag should not be interpreted as an independently verified confidence score.

## Interpretation

The model followed the proposed rule in these examples, including direct contradictions, historical qualification, and shared aliases. This supports trying the rule in a broader experiment, but does not establish reliable behavior across models, repetitions, or real corpus conflicts.

The test passed aliases and prose together under each article's evidence ID. That makes the source article identifiable, but does not separately identify which field supports a claim. It also supplied all relevant candidates by construction: it did not test whether search discovers every article sharing an alias, nor determine disclosure eligibility.

The next useful step is to test the same policy on real corpus aliases and ambiguous matches, with repeated runs and explicit evidence-source tracking. The local OpenCode temporary file `scryer-alias-policy.jsonl` contains the inputs and outputs; it is not a durable benchmark archive.
