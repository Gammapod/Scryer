"""Synthetic-only scour experiment. Locked is a visibility simulation, not encryption."""
import re
import sys
from dataclasses import dataclass


@dataclass(frozen=True)
class Record:
    id: str
    name: str
    kind: str
    sender: str
    body: str
    locked: bool = False
    key: str = ""


RECORDS = (
    Record("01", "blue.log", "log", "north", "Blue lantern in the rain.\n"),
    Record("02", "signal.txt", "message", "south", "A blue lantern glows.\n", True, "tide"),
    Record("03", "blueprint.log", "log", "north", "Red lantern; blueprints remain.\n"),
    Record("04", "empty.log", "log", "west", ""),
    *(Record(f"{i:02}", f"batch{i:02}.log", "log", "north", "common token\n") for i in range(10, 23)),
)
WORDS = re.compile(r"\w+", re.UNICODE)


def words(text):
    return WORDS.findall(text.casefold())


def parse(query):
    # A quoted value is a single lexical unit, including after a field prefix.
    token = re.compile(r'-?(?:(?:type|from):"[^"\\\r\n]*"|'
                       r'"[^"\\\r\n]*"|[^\s"\\]+)', re.IGNORECASE)
    terms = []
    position = 0
    after_and = False
    while position < len(query):
        if query[position].isspace():
            position += 1
            continue
        match = token.match(query, position)
        if not match or (match.end() < len(query) and not query[match.end()].isspace()):
            raise ValueError("invalid syntax")
        raw = match.group()
        position = match.end()
        negative = raw.startswith("-")
        if negative:
            raw = raw[1:]
        if not raw or raw.upper() in ("AND", "OR", "NOT"):
            if raw.upper() == "AND" and not negative and terms and not after_and:
                after_and = True
                continue
            raise ValueError("invalid operator")
        after_and = False
        if raw.startswith('"') and raw.endswith('"'):
            phrase = words(raw[1:-1])
            if not phrase:
                raise ValueError("empty phrase")
            terms.append((negative, "phrase", phrase))
        elif raw.lower().startswith(("type:", "from:")):
            field, value = raw.split(":", 1)
            if value.startswith('"') and value.endswith('"'):
                value = value[1:-1]
                if not value.strip() or any(ord(c) < 32 or ord(c) == 127 for c in value):
                    raise ValueError("invalid field")
            elif not re.fullmatch(r"[\w-]+", value):
                raise ValueError("invalid field")
            terms.append((negative, field.lower(), value.casefold()))
        elif raw.lower() == "*.log":
            terms.append((negative, "extension", ".log"))
        elif re.fullmatch(r"[\w]+", raw):
            terms.append((negative, "prefix", raw.casefold()))
        else:
            raise ValueError("invalid term")
    if after_and or not terms or not any(not term[0] for term in terms):
        raise ValueError("positive term required")
    return terms


def score(record, terms, include_body):
    # Fields remain separate: phrases cannot bridge metadata or body boundaries.
    fields = [record.name, record.kind, record.sender]
    if include_body:
        fields.append(record.body)
    token_fields = [words(field) for field in fields]
    exact_count = 0
    field_sum = 0
    seen = set()
    for negative, kind, value in terms:
        # Repetition cannot artificially boost a result.
        identity = (negative, kind, tuple(value) if isinstance(value, list) else value)
        if identity in seen:
            continue
        seen.add(identity)
        best = (0, 0)
        if kind == "phrase":
            for index, tokens in enumerate(token_fields):
                if any(tokens[i:i + len(value)] == value
                       for i in range(len(tokens) - len(value) + 1)):
                    best = max(best, (1, (3, 2, 2, 1)[index]))
        elif kind == "prefix":
            for index, tokens in enumerate(token_fields):
                for token in tokens:
                    if token.startswith(value):
                        best = max(best, (int(token == value), (3, 2, 2, 1)[index]))
        elif kind == "type":
            hit = record.kind.casefold() == value
        elif kind == "from":
            hit = record.sender.casefold() == value
        else:
            hit = record.name.casefold().endswith(value)
        if kind in ("prefix", "phrase"):
            hit = best != (0, 0)
        if hit == negative:
            return None
        if not negative and kind in ("prefix", "phrase"):
            exact_count += best[0]
            field_sum += best[1]
    return exact_count, field_sum


class Session:
    def __init__(self, records=RECORDS, mode="locked"):
        if mode not in ("locked", "plain"):
            raise ValueError("unknown mode")
        if len({r.id for r in records}) != len(records):
            raise ValueError("duplicate ID")
        self.records = tuple(records)
        self.mode = mode
        self.opened = set()
        self.offered = set()

    def search(self, query):
        terms = parse(query)
        ranked = []
        for r in self.records:
            relevance = score(r, terms, self.mode == "plain" or not r.locked or r.id in self.opened)
            if relevance is not None:
                ranked.append((r, relevance))
        found = [r for r, _ in sorted(ranked, key=lambda item:
                 (-item[1][0], -item[1][1], item[0].id))]
        page = found[:10]
        self.offered.update(r.id for r in page)
        return page, len(found) > 10

    def open(self, id, key=""):
        record = next((r for r in self.records if r.id == id), None)
        if record is None or id not in self.offered or (record.locked and key != record.key):
            return None
        self.opened.add(id)
        return record.body


def main():
    if len(sys.argv) != 2 or sys.argv[1] not in ("plain", "locked"):
        print("usage: python scour.py plain|locked", file=sys.stderr)
        return 2
    session = Session(mode=sys.argv[1])
    print("Synthetic fixtures only; keys are not secret; no encryption.", file=sys.stderr)
    while True:
        try:
            line = input("> ")
        except EOFError:
            break
        if line == "exit":
            break
        try:
            if line.startswith("scour "):
                hits, more = session.search(line[6:])
                for r in hits:
                    print(f"{r.id} {r.name} type:{r.kind} from:{r.sender}" +
                          (" [locked]" if r.locked and r.id not in session.opened else ""))
                print("[more results omitted]" if more else "[end]")
            elif line.startswith("open "):
                # Input may be echoed or captured. Do not use real keys.
                parts = line.split()
                if len(parts) not in (2, 3):
                    raise ValueError("usage: open ID [key]")
                result = session.open(parts[1], parts[2] if len(parts) == 3 else "")
                if result is None:
                    print("[unavailable]")
                else:
                    print("[body follows; terminal adds display framing]")
                    sys.stdout.write(result)
                    print("\n[end body]")
            else:
                print("commands: scour QUERY, open ID [key], exit")
        except ValueError as error:
            print(f"[invalid: {error}]")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
