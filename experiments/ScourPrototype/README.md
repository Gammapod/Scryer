# Synthetic scour comparison

Run from the repository root:

```
python experiments/ScourPrototype/test_scour.py
python experiments/ScourPrototype/scour.py locked
python experiments/ScourPrototype/scour.py plain
```

Try `scour "blue lantern"`, `scour type:message`, `open 02 tide`,
then repeat the phrase. `open 02 wrong` demonstrates recovery. Input is
potentially echoed or captured; the key is a public fixture, not a secret.
No real records or keys are accepted. Exit with `exit` or EOF.

This is not encryption: both modes contain plaintext fixtures in source and
memory. `locked` simulates a visibility policy: name, type and sender are public;
body is searchable when unlocked or for records not marked locked. `plain`
searches every body even before opening, although opening a locked fixture still
requires its key. Search returns metadata only, without excerpts or match
reasons. The terminal open display adds framing and a newline; the in-memory
open method returns the exact original string, not a byte-exact output protocol.

Terms use Unicode casefold and `\w+` tokenization, without Unicode normalization
or stemming. Bare terms match token prefixes; all terms are ANDed, with optional
literal `AND`. A double-quoted phrase matches consecutive whole tokens in one
field, punctuation and whitespace notwithstanding. `-` negates a term or phrase;
at least one positive term is required. `type:` and `from:` match the entire
public field exactly after casefolding, not as tokens or prefixes: for example
`type:"cargo notice"` and `from:"port claims clerk"`. Single-word values may
be unquoted. Whitespace and punctuation inside a quoted field value are
significant, unlike token phrases. `-from:"port claims clerk"` excludes an
exact field value. `*.log` matches the filename suffix. Other wildcards, OR,
NOT and escape syntax are unsupported. Blank values, unterminated or adjacent
quotes, and leading, repeated or trailing `AND` are rejected. This is not a
complete query language.

Results rank deterministically using only searchable fields. For each distinct
positive bare term or phrase, select its strongest field match: exact whole-token
matches and phrases outrank prefixes; within that quality, filename outranks
type or sender, which outrank body. Sum exact-match counts first, then field
weights (3, 2, 2, 1); ties use ordinal ID. Field filters, exclusions and
extension filters only restrict matches and do not change rank. Repeated terms
do not boost rank. This simple heuristic may favor an exact body token over a
filename prefix and may shift after opening; it is not a relevance guarantee.
It gives no particular guarantee that a desired record survives the cap.

At most ten results are shown, with an omission indicator and no pagination or
count. Only previously shown IDs can be opened.
IDs are unique; duplicate names are separate results. Successful opening changes
body search eligibility for the process session only. Nothing enters Scryer
history, dowsing, oracle, provider input, logs or a database. Search output can
still expose a match through presence, exclusion and ordering, even without
snippets; a capped list may hide useful matches.

Before any real-data design, explicitly classify every field and derived index,
including filename, type, sender and locked status. Public type/from may reveal
identities or sensitive associations; record bodies may contain competing
metadata and must not silently redefine public fields. Decide whether opened
content becomes ordinary search evidence, how provenance and session reset
work, whether oracle graph metadata can expose it, and what can leave for a
provider. Current Scryer has no such eligibility boundary. Encryption, key
management, persistence, indexing, recovery and security require independent
design and review; this mock establishes none.
