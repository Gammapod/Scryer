"""Disposable in-memory synthetic catalog; not a vault or YAML parser."""

from dataclasses import dataclass
import re


class InvalidFixture(ValueError):
    pass


@dataclass(frozen=True)
class Document:
    id: str
    kind: str
    metadata: tuple[tuple[str, str], ...]
    body: str


def identity(value):
    # Deliberately narrower than a future authored identity format.
    if not isinstance(value, str) or not re.fullmatch(r"[A-Za-z][A-Za-z0-9_.-]*", value, re.ASCII):
        raise InvalidFixture("invalid identity")
    return value.lower()


def parse_markdown(text):
    if not isinstance(text, str):
        raise InvalidFixture("invalid Markdown")
    lines = text.splitlines(keepends=True)
    if not lines or lines[0] not in ("---\n", "---\r\n"):
        raise InvalidFixture("missing opening metadata delimiter")
    metadata = {}
    end = None
    for i, line in enumerate(lines[1:], 1):
        if line in ("---\n", "---\r\n", "---"):
            end = i
            break
        # A small, unquoted ASCII-key/string-value subset, not general YAML.
        match = re.fullmatch(r"([a-z_][a-z0-9_]*): ([^\r\n]+)(?:\r\n|\n)?", line, re.ASCII)
        if not match or match[1] in metadata or match[2] != match[2].strip():
            raise InvalidFixture("invalid or duplicate metadata")
        metadata[match[1]] = match[2]
    if end is None:
        raise InvalidFixture("missing closing metadata delimiter")
    doc_id = metadata.get("id")
    identity(doc_id)
    kind = metadata.get("scryer_kind", "knowledge")
    if kind not in ("knowledge", "record"):
        raise InvalidFixture("unknown kind")
    return Document(doc_id, kind, tuple(metadata.items()), "".join(lines[end + 1:]))


def compile_graph(markdown_documents, sidecar):
    """All-or-nothing validation; sidecar is already structured, not parsed YAML."""
    documents = {}
    for text in markdown_documents:
        doc = parse_markdown(text)
        key = identity(doc.id)
        if key in documents:
            raise InvalidFixture("duplicate identity")
        documents[key] = doc

    def resolve(value):
        key = identity(value)
        if key not in documents:
            raise InvalidFixture("unresolved identity")
        return documents[key]

    if not isinstance(sidecar, dict) or set(sidecar) != {"version", "relationships"} or type(sidecar["version"]) is not int or sidecar["version"] != 1 or not isinstance(sidecar["relationships"], list):
        raise InvalidFixture("invalid sidecar")
    edges = []
    for edge in sidecar["relationships"]:
        if not isinstance(edge, dict) or set(edge) != {"subject", "predicate", "object", "sources"}:
            raise InvalidFixture("invalid edge")
        subject, obj = resolve(edge["subject"]), resolve(edge["object"])
        predicate = edge["predicate"]
        if not isinstance(predicate, str) or not re.fullmatch(r"[a-z]+(?:_[a-z]+)*", predicate, re.ASCII) or not isinstance(edge["sources"], list):
            raise InvalidFixture("invalid edge fields")
        sources = []
        for source in edge["sources"]:
            if not isinstance(source, dict) or set(source) != {"article"}:
                raise InvalidFixture("unsupported source")
            sources.append(resolve(source["article"]).id)
        edges.append((subject.id, predicate, obj.id, tuple(sources)))
    return documents, tuple(edges)


DOCUMENTS = (
    "---\nid: beacon\ntype: location\n---\nA synthetic beacon.\n",
    "---\nid: harbor\n---\n# Harbor\nSynthetic knowledge.\n",
    "---\nid: letter\nscryer_kind: record\ntype: letter\n---\nDear keeper,\n\nThe beacon is dark.\n",
    "---\nid: log\nscryer_kind: record\n---\n# Log\nA different account.\n",
)
SIDECAR = {"version": 1, "relationships": [
    {"subject": "BEACON", "predicate": "associated_with", "object": "letter", "sources": [{"article": "harbor"}]},
    {"subject": "letter", "predicate": "associated_with", "object": "beacon", "sources": []},
    {"subject": "letter", "predicate": "associated_with", "object": "log", "sources": []},
    {"subject": "harbor", "predicate": "associated_with", "object": "beacon", "sources": [{"article": "letter"}]},
]}


if __name__ == "__main__":
    import sys
    if len(sys.argv) != 1:
        raise SystemExit("This synthetic-only experiment accepts no arguments.")
    docs, edges = compile_graph(DOCUMENTS, SIDECAR)
    print(f"Synthetic catalog: {len(docs)} documents, {len(edges)} associations.")
    for subject, predicate, obj, sources in edges:
        print(f"{subject} ({docs[identity(subject)].kind}) --{predicate}--> {obj} ({docs[identity(obj)].kind}); source references: {len(sources)}")
    print("Associations and source references do not establish narrative truth.")
