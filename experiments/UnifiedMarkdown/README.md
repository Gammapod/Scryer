# Synthetic unified Markdown graph spike

Run from the repository root:

```
python -B experiments/UnifiedMarkdown/experiment.py
python -B -m unittest discover -s experiments/UnifiedMarkdown -p "test_*.py"
dotnet run --project experiments/UnifiedMarkdown/CatalogCheck
```

The command accepts no inputs and uses only embedded synthetic strings and
structured sidecar-shaped data. It reads no vault, invokes no provider, and
does not change the app. Edges are associations, not proof of narrative truth.
Sources are retained references, not automatically evidence.

This is not a YAML parser or a proposed authoring specification. Its deliberately
restricted frontmatter requires an opening `---` line and a closing `---` line,
LF or CRLF; the closing delimiter may end at EOF. Metadata lines must be unique
lowercase ASCII keys and nonempty raw values in `key: value` form, with
no surrounding value whitespace. Values are not YAML-decoded: quotes and
other syntax, if present in ordinary metadata, are retained literally.
`id` is required and restricted to an ASCII
letter followed by letters, digits, `_`, `-` or `.`. Missing `scryer_kind` means
knowledge; only exact `knowledge` and `record` are accepted. `type` is ordinary
metadata, never a classifier. Duplicate or malformed fields, missing delimiters,
invalid IDs and unknown markers reject the entire graph. Other YAML features
are not supported; do not use this parser for real files.

Body starts immediately after the closing delimiter's line ending and retains
all subsequent characters exactly, including blank lines, headings, subsequent
`---`, CRLF and the presence or absence of a trailing newline. Metadata is
stored separately. This is string preservation, not a byte-level encoding or
terminal-safety guarantee.

The in-memory version-1 sidecar structure uses `subject`, `predicate`, `object`
and required `sources`, with source `article` references. IDs resolve across
both kinds case-insensitively, and any invalid, missing or duplicate identity
or unresolved endpoint/source rejects the whole graph. Predicates use lowercase
snake_case; sources may be empty. Optional `time`, source headings, actual YAML
sidecar parsing and full existing compiler compatibility are not implemented.
The built-in fixture covers knowledge-to-record, record-to-knowledge,
record-to-record and knowledge-to-knowledge edges.

This spike implements no encryption, source-citation semantics, package runtime,
access-aware projection, confidentiality policy or migration. The application
now excludes marked records from newly compiled knowledge packages, but older
packages are not reclassified, and vault records are not yet readable through
the interactive record protocol.

## Real compiler check

`CatalogCheck` is a separate .NET executable with built-in synthetic files and
no accepted arguments. It uses YamlDotNet and the current vault and sidecar
compiler, checking that the production result separates record bodies from
knowledge sections. It then constructs a *separate synthetic mixed graph*
to verify actual YAML relationships across both kinds, including a record used
as a headed source. That mixed graph is not produced by the application compiler
or package and is not an interactive access boundary.

The check rejects missing frontmatter or ID and invalid mixed-graph references.
The application compiler warns and skips malformed or ambiguous classification;
record identity collisions still fail. Other knowledge metadata and relationship
problems may also warn.
It preserves decoded body strings, not original file bytes. It writes and
deletes only its temporary synthetic fixture, never reads a user vault, and
makes no provider calls.
