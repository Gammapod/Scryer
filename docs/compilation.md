---
purpose: "Technical reference for vault compilation, metadata and local inspection."
primary_audience: [scryer-dev]
when_to_read: "When changing compilation, retrieval, metadata handling or packages."
when_to_update: "When implemented compilation, metadata, search or inspection changes."
---

# Compilation and metadata

This is application behavior, not an editorial standard or a statement of
setting facts. The [authorship guide](../Contents/Authorship%20Guide.md) contains
author-owned conventions; the [invariants](invariants.md#knowledge-compilation-and-search)
are the test trace. Compilation reads but does not modify the vault.

## Compile and inspect

From the repository root, with the .NET SDK specified by `global.json`:

```powershell
dotnet run --project src/Scryer -- --compile-vault Contents scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-sqlite scryer-vault.sqlite "example"
dotnet run --project src/Scryer -- --inspect-links scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-relationships scryer-vault.sqlite "example"
dotnet run --project src/Scryer -- --knowledge scryer-vault.sqlite
```

These commands do not invoke a provider. Compilation refuses to overwrite an
existing output; review warnings, which can identify omitted files or edges.
Rebuild existing packages and embedded builds after source changes. Inspections
and exports may expose local paths, IDs, authored text and relationships; review
them before sharing. Scores and graph connectivity do not establish narrative
truth or relevance.

`--inspect-sqlite` reports matching section metadata and scores;
`--inspect-links` shows directed links and weakly connected components,
including isolated documents. `--inspect-relationships` requires v5 and shows
incoming and outgoing knowledge-graph relationships, provenance and sources
for ranked section hits; multiple hits from one article can repeat its edges.

## Classification and disclosure

Markdown is discovered recursively, including unreviewed material; relationship
sidecars are also read. Other non-Markdown files and filesystem reparse points
are ignored. Missing `scryer_kind` or `knowledge` identifies knowledge;
`record` identifies a record. Malformed or unsupported frontmatter and invalid
kinds are warned and skipped. Scalar YAML aliases are supported; collection or
cyclic aliases, merge keys and more than 128 aliases are not. Quarantined paths
and basenames block wiki-link fallback.

Knowledge retains full Markdown and frontmatter, and is split into searchable
sections at headings. Missing knowledge IDs get provisional path identities;
duplicate knowledge IDs are reported, not reconciled. Search uses SQLite
full-text indexing and ranking; result scores do not make a claim authoritative.
The article-level `discoverability` field adjusts the relevance of matching
sections on a provisional 1–5 scale, with 3 neutral. Missing or invalid values
rank neutrally; invalid values warn without dropping the article. The adjustment
neither creates matches nor restricts access, and later selection and result
limits can change what is presented. Values 1–5 (including quoted digits) use
approximate multipliers 0.67, 0.83, 1, 1.17 and 1.33. Compatible existing
packages read this from retained Markdown, but vault edits require recompilation.
Title/alias-only sibling sections are suppressed when their article has direct
section matches; frontmatter-only matches are fallback. Common question words,
and `like` in multiword searches, are ignored. These heuristics can miss results.

Records need nonblank scalar `id`, `name`, `type` and `sender`. A record ID
collision aborts compilation. Eligible records enter a separate plaintext
catalog, not the knowledge index or knowledge-only graph, but can enter the
mixed graph. Keys `key`, `password`, `encrypted`, `encryption`, `decrypt` and
`locked` cause a record to be omitted regardless of value; Markdown records are
plaintext, not protected by keys. Existing
packages are not reclassified automatically.

`hidden: true` excludes a file before indexing and graph construction. The
compiler validates it as a YAML boolean; invalid forms warn and skip the file.
Plain `true`, `True` and `TRUE` are accepted; `"true"` is a string and is
invalid. Explicit YAML boolean tags are also accepted.
Readable hidden paths, IDs and aliases also block relevant link and sidecar
resolution. This is a compilation filter, **not secrecy**: included text,
diagnostics and old packages can still disclose information. Packages and
bundled executables are extractable and are not access control.

`apocrypha_allowed` is article-scoped: only an explicit YAML boolean true
qualifies knowledge for editorial apocrypha; false, missing and invalid values
do not. Invalid values warn without excluding otherwise valid knowledge.
There is no directory, link or section inheritance. The v5 metadata reader
interprets retained Markdown without a schema migration; identify the owning
article, not a matching title or graph score. This permission does not secure
content or establish a narrative fact. The legacy apocrypha command does not
use this editorial eligibility policy.

`starting_research: true` marks a knowledge article for selection in the
editorial opening turn. Only an explicit plain YAML boolean true qualifies;
false, missing and invalid values do not. The marker does not inherit from a
directory, link or section and does not apply to records. It is interpreted from
the Markdown retained in a package, so rebuild the package after changing the
vault. It is not an access-control rule or a statement of narrative truth.

## Links and relationships

Wiki links resolve against paths, unique filenames or aliases, including unique
headings; unresolved or ambiguous references warn rather than becoming edges.
The extractor is not a full Obsidian parser. `*.relationships.yaml` files
describe authored directed edges and optional source headings. Endpoints and
sources require uniquely matching authored IDs; provisional IDs do not qualify.
Invalid entries warn and are omitted. A minimal sidecar looks like:

```yaml
version: 1
relationships:
  - subject: person.example
    predicate: located_in
    object: place.example
    time: "before the event"
    sources:
      - article: chronicle.example
        heading: Exact heading
```

IDs resolve uniquely, case-insensitively. The predicate must be lowercase
snake_case, but no type vocabulary is enforced. `sources` is required but may
be empty; `time` and source `heading` are optional nonempty strings. A supplied
heading must match exactly one heading, including case and punctuation. Invalid
sidecar files are rejected; duplicate valid relationships remain distinct.
Hidden IDs can block endpoints and sources, even on an included-ID collision.

Resolved knowledge-to-knowledge wiki links can produce generic `linked_to`
associations, at most one per unordered article pair; a valid authored sidecar
edge in either direction suppresses the derived association. Original directed
wiki links remain separate. Relationship labels, metadata and links are
navigation data, not proof of an assertion. The mixed graph can include records;
the editorial SQLite source currently uses the knowledge-only graph.

## Offline search diagnostics

```powershell
dotnet run --project src/Scryer -- --compare-search scryer-vault.sqlite "first query" "second query"
dotnet run --project src/Scryer -- --compare-discoverability scryer-vault.sqlite "notes/example.md" "example phrase"
dotnet run --project src/Scryer -- --inspect-inquiry scryer-vault.sqlite "example phrase"
```

Compare-search accepts two to eight separately quoted queries.
Discoverability comparison requires the exact case-sensitive package-relative
article path and compares four profiles; an incorrect path and an article with
no matching section are both reported as no match. These are local reports,
not a simulation of provider selection or answers. Queries, paths and headings
may contain sensitive information. Other local tools such as `--preview-snippets`
can additionally print source text, and `--export-mermaid` can disclose graph
identities and record relationships; review output before sharing.

For exact limits, YAML rules, version compatibility and named checks, consult
the [invariants](invariants.md#knowledge-compilation-and-search). The
[archived compilation manual](archive/vault-compile.md) preserves the older
detailed examples and historical checkpoints; verify them against current
code and invariants before relying on them.
