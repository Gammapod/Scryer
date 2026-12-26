"""Embedded fixtures only: python -B experiments/EditorialTurn/demo.py [--json]."""
from dataclasses import asdict
import json
import sys
from editorial import (Answer, Edge, Graph, Key, Node, Runner, ScriptedAdapters,
                       Selection, SyntheticCatalog)


def fixture():
    def key(article, section=""):
        return Key("synthetic-v1", article, section)
    nodes, edges, bodies = [], [], {}
    for article, allowed in (("a", True), ("b", True), ("c", None), ("d", False)):
        root, section = key(article), key(article, "s1")
        nodes += [Node(root, f"Fixture {article}", apocrypha_allowed=allowed),
                  Node(section, f"Fixture {article}", "Synthetic section",
                       apocrypha_allowed=allowed)]
        edges.append(Edge(root, "membership", section, "fixture:membership"))
        bodies[section] = f"Synthetic source {article}: the test indicator has value {article.upper()}."
    edges += [Edge(key("a"), "associated", key("b"), "fixture:authored", (key("a"),)),
              Edge(key("c"), "linked_to", key("a"), "fixture:link"),
              Edge(key("a"), "associated", key("d"), "fixture:authored")]
    search = {"first": (key("a", "s1"),), "follow-up": (key("b", "s1"),),
              "failure": (key("a", "s1"),)}
    return SyntheticCatalog("synthetic-v1", Graph(tuple(nodes), tuple(edges)), bodies, search)


def demonstration():
    runner = Runner(fixture(), ScriptedAdapters((
        {"Augury": Selection(("e1",), False, False),
         "Scry": Answer("The fixture supports a bounded factual answer.", ("e1",), True, True),
         "Apocrypha": Answer("Fictional illustration: an imaginary observer compares the indicators.", ("e1", "e2"))},
        {"Augury": Selection(("e1",), True, None),
         "Scry": Answer("The fixture leaves the requested explanation open.", ("e1",), False, True),
         "Speculate": Answer("Hypothesis only: the two indicators might be related.", ("e1", "e2"))},
        {"Augury": Selection(("e1",), True, False),
         "Scry": Answer("This accepted answer must survive the next stage.", ("e1",), True, True),
         "Apocrypha": RuntimeError("private scripted diagnostic")},
        {},
    )))
    for query in ("first", "follow-up", "failure", "empty"):
        runner.run(query)
    return runner


def main():
    if sys.argv[1:] not in ([], ["--json"]):
        print("Usage: demo.py [--json]; embedded synthetic fixtures only.", file=sys.stderr)
        return 2
    runner = demonstration()
    if sys.argv[1:] == ["--json"]:
        print(json.dumps({"packets": [asdict(p) for p in runner.packets],
                          "chat": [asdict(c) for c in runner.chat()],
                          "research": asdict(runner.research())}, indent=2))
        return 0
    print("OFFLINE SYNTHETIC EDITORIAL TURN — no product command or provider")
    for p in runner.packets:
        print(f"\nTurn {p.turn}: {p.query} [{p.status}]")
        for s in p.stages:
            print(f"  {s.name}: {s.status} ({s.reason})")
        print(f"  Sufficiency: assessed={p.sufficient}, effective={p.effective_sufficiency}")
        for r in p.responses:
            print(f"  [{r.mode}] {r.text}")
        print("  Oracle: " + ", ".join(
            f"{s.article.article} (core={s.connected_core}, score={s.inverse_degree})"
            for s in p.suggestions))
    print("\nRecent packet IDs:", [p.turn for p in runner.recent()])
    print("Direct research sections:", [k.article + "/" + k.section for k in runner.research().direct_sections])
    print("Use --json for exact projections, graph provenance and accepted chat.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
