# Contents and search

Put Markdown articles in `Contents` or select another directory with
`--vault <directory>`. `Contents/Example.md` and `Contents/Lipends.md`
demonstrate a small linked corpus.
Personal files under `Contents` are ignored by Git by default; do not force-add
private content. Git ignore rules do not protect previously tracked files.

The compiler discovers Markdown recursively and splits articles into searchable
sections at headings. YAML frontmatter can supply an `id` and `aliases`; missing
or duplicate IDs produce warnings, not rejected articles. Markdown and
frontmatter are retained in the local package. Authored wiki links are recorded
and uniquely resolved links form an experimental directed graph; unresolved or
ambiguous links produce warnings. See `--inspect-links` in the manual.
Non-Markdown files and filesystem reparse points are ignored.

Search uses SQLite full-text indexing with English stemming and experimental
ranking. It can use headings, text, titles, aliases and frontmatter; it does
not guarantee relevance or access control. Selected excerpts may be sent to
the configured model provider. See the [vault and compilation manual](vault-compile.md)
for authoring and compilation details.
