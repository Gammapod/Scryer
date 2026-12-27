---
purpose: "Author-facing reference for vault formats, compilation, and local inspection."
when_to_read: "When preparing a vault, compiling a package, or reviewing its contents."
when_to_update: "When supported vault formats, compilation, or related inspection tools change."
---

# Vault and compilation manual

This reference describes implemented behavior, including experiments, not an
editorial standard or a promise of discovery. For interactive use see the
[CLI guide](cli.md); for other operational details see the [manual](manual.md).
Compilation does not alter the vault.

## Compile and inspect

With the .NET 10 SDK, run from the repository root:

```powershell
dotnet run --project src/Scryer -- --compile-vault Contents scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-sqlite scryer-vault.sqlite "example"
dotnet run --project src/Scryer -- --inspect-links scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-relationships scryer-vault.sqlite "example"
dotnet run --project src/Scryer -- --knowledge scryer-vault.sqlite
```

Compilation creates a new package and refuses to overwrite an existing file.
It reports included knowledge files and metadata/link warnings. Warnings can
indicate omitted files or relationships; review them. Record ID collisions can
stop compilation. Startup normally compiles `Contents` into a temporary package;
an existing or embedded package must be rebuilt to reflect vault changes. These
offline compile and inspection commands make no provider call.
Startup directs users to `--compile-vault` for warning details; diagnostics can
include local paths and authored link text.

`--inspect-sqlite` reports matching section metadata and scores, not generated
answers. `--inspect-links` reports directed wiki links and weakly connected
components, including isolated documents. `--inspect-relationships` reports
incoming and outgoing compiled semantic relationships for up to 50 ranked
section results, including sidecar provenance and sources where available; it
requires a v5 package. Reports may expose authored paths, IDs, headings, link
text and other metadata. Search scores and graph connections do not establish
relevance or narrative truth.

For graph export, search comparison and other development diagnostics, see
[development tools](development-tools.md).
Review diagnostics, packages and exports before sharing: they may contain
setting information or author-facing notes. Selected source material may be sent
to a configured provider during a session. Local packages and bundled
executables are not access control.

## Markdown classification

The compiler recursively examines Markdown under the vault, including unreviewed
content, and reads `*.relationships.yaml` sidecars. Other non-Markdown files and
filesystem reparse points are ignored. Missing `scryer_kind`, or
`scryer_kind: knowledge`, identifies knowledge; `scryer_kind: record` identifies
a record. Unknown or non-scalar kinds, malformed or unterminated frontmatter,
and unsupported YAML constructs warn and skip the file. Scalar YAML aliases are
supported; collection aliases, cyclic aliases, merge keys and more than 128
aliases cause the file to be skipped.

Knowledge retains full Markdown and frontmatter in the package and is split into
searchable sections at headings. IDs, titles, headings, aliases, links and paths
are recorded. Knowledge without an ID receives a provisional path identity;
duplicate knowledge IDs are reported but not resolved.

### Records

Records require nonblank scalar `id`, `name`, `type` and `sender` frontmatter.
The decoded text after frontmatter is the body. Invalid display metadata warns
and makes the record unavailable. An ID collision involving a record aborts
compilation. Eligible records enter a separate plaintext catalog for `scour`
and `read`, not the knowledge index or knowledge-only graph; eligible records
can also enter the mixed graph.

Markdown records are **plaintext and unlocked**; encryption is not
implemented. Any frontmatter key `key`, `password`, `encrypted`, `encryption`,
`decrypt` or `locked`, regardless of value, causes the record to be warned
about and omitted. Other metadata is not interpreted as protection. Record
contents are extractable from local packages and bundled executables.
Legacy packages without a record catalog must be rebuilt and reviewed: they do
not automatically acquire records and may have compiled record text as knowledge.
The retired JSON runtime store is not an authoring workflow; its isolated
experiment remains in the [store README](../experiments/ScourStore/README.md).
Knowledge text and diagnostics may independently mention records even in newly
compiled packages.

### Hidden files

`hidden: true` omits a Markdown file before knowledge and record classification,
indexing and both graphs. Plain `true`, `True` and `TRUE` hide; plain `false`,
`False`, `FALSE` and a missing key do not. Explicit YAML boolean tags are
accepted. Quoted strings, other tags, null, numbers and collections warn and
skip the file.

Hidden paths, basenames and readable IDs and aliases block wiki-link fallback.
Readable hidden IDs also block sidecar endpoints and sources, even if an
included ID collides. These references warn and are not compiled as edges;
malformed frontmatter can prevent recognition of IDs or aliases. This filter
applies at compilation: rebuild existing or bundled packages. Included text,
links and diagnostics can still mention hidden material. It is not secrecy or
access control.

### Apocrypha permission metadata

The compiler now validates the article-frontmatter field:

```yaml
apocrypha_allowed: true
```

Only an explicit YAML boolean true grants eligibility. Plain `true`, `True`,
`TRUE` and explicit boolean tags are accepted; false is retained as explicit
denial. Missing is ineligible. Quoted strings, `yes`, numbers, null, other tags
and collections are invalid/ineligible and produce a fixed compiler warning,
without dropping otherwise valid knowledge. Malformed/ambiguous frontmatter
continues to quarantine the document. Existing scalar-alias rules apply.

This is **article-scoped** metadata, not a new section-frontmatter syntax.
There is no directory, link, subject-ID or section override inheritance.
The local author guide and an existing article header were read to verify the
top-level boolean form; this was not a full vault audit or canon change.
The Python experiment's independent article/section flags were provisional and
must not be copied into the production schema.

`VaultDocument.Apocrypha` and the read-only
`SqliteKnowledgePackage.ReadEditorialMetadata(packagePath)` expose
`Allowed`, `Denied`, `Missing` or `Invalid`. Catalog entries retain exact source
path and authored/provisional ID; duplicate authored IDs are not merged. Paths
are package-local: callers must keep package identity and resolve selected
sections to their owning article, never match titles or infer permission from
graph scores. Records have no entry in this knowledge-article catalog.

Packages remain **v5**, with no new table, column, extension marker or migration.
Both new and already compatible v5 packages are interpreted from retained original
Markdown; a missing field stays ineligible. No metadata is written back and no
missing permission is inferred. Missing/broken catalogs or non-v5 packages fail
explicitly; rebuild unsupported packages through the ordinary reviewed workflow.
The reader scans full retained Markdown and has no bounded package-I/O claim.

This checkpoint exposes metadata for the upcoming editorial workflow only.
**Legacy apocrypha, factual search/scry and Oracle behavior is unchanged**; no
production command enforces this permission yet. It is not an access-control
or secrecy feature. Verify with synthetic inputs using
`dotnet run --no-restore --project tests/EditorialMetadataChecks`.

## Wiki links and relationships

Wiki links resolve by vault path, unique filename or alias, including unique
heading targets. Unresolved or ambiguous links are reported rather than added
as edges. Extraction uses a regular expression and may include code or embeds;
Obsidian block links and complex heading paths are not resolved. Existing v1/v2
packages must be rebuilt for graph inspection.

### Relationship sidecars

Distributed `*.relationships.yaml` files may be up to 1 MiB each:

```yaml
version: 1
relationships:
  - subject: person-id
    predicate: located_in
    object: place-id
    time: "before the war"
    sources:
      - article: chronicle-id
        heading: Exact heading
```

Subject, object and source article IDs must uniquely match authored Markdown IDs
case-insensitively; provisional path IDs do not qualify. The predicate is a
lowercase snake_case relationship type, not an article ID. Its spelling is
validated, but no type vocabulary is enforced. `sources` is required but may be
empty. `time` and source `heading` are optional nonempty strings; a heading must
match exactly one actual heading, preserving case and punctuation. Invalid
entries are omitted with warnings; invalid files, unknown keys, aliases and
excessive nesting are rejected. Authored duplicate relationships remain distinct.

The v5 package stores authored edges, ordered sources and sidecar provenance.
Newly compiled packages also include a unified graph with typed knowledge and
record nodes: sidecar edges can connect either kind, and a source can reference
an unheaded record. Eligible records are included whether or not read in a
session. A relationship involving a record does not assert that the record's
account is true.

### Derived associations and graph use

Compilation experimentally converts resolved knowledge-to-knowledge wiki links
into generic `linked_to` relationships: at most one per unordered pair of
different documents, directed as the first resolved link. Any valid sidecar
relationship between the pair in either direction suppresses it. Both endpoints
need authored IDs unique case-insensitively across all documents, including
provisional path identities. Unresolved links or headings cannot contribute.
Derived associations have no sidecar, time or sources; they indicate association,
not an authored claim. Original directed wiki links remain separate, including
duplicates and self-links. Wiki edges to records are not derived.

Rebuild to acquire derived relationships or the mixed graph. Existing v5
packages without the unified extension remain usable; incomplete or invalid
extensions fail when explicitly loaded. Oracle and `preview-oracle` use the
mixed graph; apocrypha, related-topic menus and existing graph inspection and
navigation use the knowledge-only graph. Search ranking and scry evidence
selection do not use semantic relationships. Oracle may disclose graph
identities, record metadata and predicates to its provider; its `linked_to`
predicate alone does not prove an authored relationship. Graphs are neither
access filters nor relevance guarantees.

## Search and discoverability

Search uses SQLite full-text indexing, stemming and experimental ranking.
Repeated titles and aliases are downweighted; matching section headings and
text are favored. Title/alias-only siblings are filtered when a note has direct
section matches; frontmatter-only matches are a fallback when no title, alias,
heading or body matches exist. Common question words are ignored, as is `like`
in multiword searches. These heuristics can miss relevant sections or metadata.
The glossary's relationships are not automatically applied as search hints.

An experimental article-level frontmatter field adjusts search ranking:

```yaml
discoverability: 2
```

Values `1` through `5` apply provisional multipliers of approximately 0.67,
0.83, 1.00, 1.17 and 1.33 respectively to the positive full-text relevance
score for every matching section. Higher values favor a result; `3` is neutral.
Missing, malformed or out-of-range values use `3`; compilation warns for an
invalid field but retains the article. Quoted digits are accepted. A stronger
lexical match can still outrank a higher value, and a matching section can fall
outside bounded results. This does not create matches or restrict access.
Candidate promotion and provider selection can further affect what is presented.
Scores and labels are not claims about truth or secrecy.

Search reads retained Markdown metadata at search time, including in compatible
existing packages; changes to vault files require recompilation. The additional
YAML parsing cost has not been measured. Frontmatter itself can match fallback
searches.

To compare experimental weighting profiles offline:

```powershell
dotnet run --project src/Scryer -- --compare-discoverability sample.sqlite "notes/example.md" "example phrase"
```

The path must be the exact case-sensitive vault-relative path in the package.
The report compares neutral, current, strong and very-strong profiles, showing
ranked sections and the target's best rank and top-50 status. A wrong path or
an article with no matching section is reported as no match. This does not
simulate later selection or answers, and top-50 presence is not a discovery
guarantee. Output exposes queries, paths and headings but not section bodies.
It makes no provider call. See [development tools](development-tools.md)
for detailed profile values and other diagnostic limitations.
