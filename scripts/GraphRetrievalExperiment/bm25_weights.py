"""Offline field-weight comparison; read-only package, no provider requests.

Usage: python bm25_weights.py PACKAGE SEED_MD CHECK_JSON PRODUCTION_EXPORT USER_EXPORT [suppression]
Exports must be generated against PACKAGE by the existing C# search harness.
"""
import json
import re
import sqlite3
import sys
from collections import Counter
from pathlib import Path

if len(sys.argv) not in (6, 7) or (len(sys.argv) == 7 and sys.argv[6] != "suppression"):
    raise SystemExit(__doc__)
package, seed_file, check_file, production_file, user_file = map(Path, sys.argv[1:6])
db = sqlite3.connect(package.resolve().as_uri() + "?mode=ro", uri=True)
stop = set("what who where why how when the are does do is a an of and tell me about they their them".split())
suppression_experiment = len(sys.argv) == 7
profiles = ({"baseline": (.5, True), "no_suppression": (.5, False),
             "boost_suppressed": (6, True), "boost_unsuppressed": (6, False)}
            if suppression_experiment else
            {"baseline": (.5, True), "medium": (4, True),
             "near_heading": (6, True), "equal_heading": (8, True)})
seed = seed_file.read_text(encoding="utf-8")
labels = {}
for m in re.finditer(r"## (R\d+) — [^\n]+\n(.*?)(?=\n## R\d+|\Z)", seed, re.S):
    essential = m[2].split("**Essential evidence:**", 1)[1].split("**Optional evidence:**", 1)[0]
    anchors = []
    for line in essential.splitlines():
        paths = re.findall(r"`(Contents/[^`]+\.md)`", line)
        if paths:
            headings = re.findall(r"`#{1,6}\s+([^`]+)`", line)
            if "unheaded body" in line:
                headings.append("(preamble)")
            anchors.extend((paths[0][9:], h) for h in headings)
    labels[m[1]] = anchors
for item in json.loads(check_file.read_text(encoding="utf-8")):
    labels[item["id"]] = [tuple(a) for a in item["anchors"]]
assert sum(len(v) for k, v in labels.items() if k.startswith("R")) == 28
sections = list(db.execute("SELECT id,source_path,heading,body FROM sections"))
for anchor in (a for anchors in labels.values() for a in anchors):
    assert sum((r[1], r[2]) == anchor for r in sections) == 1, anchor

def read_rows(path):
    return [json.loads(line) for line in path.read_text(encoding="utf-8-sig").splitlines()]

rows = read_rows(production_file) + [r for r in read_rows(user_file) if r["id"].startswith("U")]
assert len({r["id"] for r in rows}) == len(rows)

def query_terms(query):
    # .NET's \p{L}\p{N} differs from Python \w for underscores; omit those.
    terms = list(dict.fromkeys(t.lower() for t in re.findall(r"[^\W_]+", query, re.UNICODE)
                              if t.lower() not in stop))
    return [t for t in terms if t != "like"] if len(terms) > 1 else terms

def search(query, weight, suppress):
    terms = query_terms(query)
    if not terms:
        return []
    expr = " OR ".join('"' + term + '"' for term in terms)
    def run(expression):
        sql = """SELECT s.id,s.source_path,s.heading,s.body
                 FROM section_search JOIN sections s ON s.id=section_search.rowid
                 LEFT JOIN documents d ON d.source_path=s.source_path
                 WHERE section_search MATCH ?
                 ORDER BY bm25(section_search, ?, 8.0, ?, 3.0, 0.1),
                          s.record_id,s.heading"""
        return list(db.execute(sql, (expression, weight, weight)))
    hits = run("{title heading aliases body} : (" + expr + ")")
    if not hits:
        return run(expr)[:50]
    if not suppress:
        return hits[:50]
    direct = run("{heading body} : (" + expr + ")")
    paths = {h[1] for h in direct}
    direct_keys = {(h[1], h[2], h[3]) for h in direct}
    return [h for h in hits if h[1] not in paths or (h[1], h[2], h[3]) in direct_keys][:50]

ranked = {}
for row in rows:
    ranks = {name: search(row["query"], w, suppress) for name, (w, suppress) in profiles.items()}
    expected = [h["section_id"] for h in row["hits"]]
    actual = [h[0] for h in ranks["baseline"]]
    if expected != actual:
        raise SystemExit(f"Baseline mismatch for {row['id']}: export/package or implementation differs")
    ranked[row["id"]] = ranks
print("Baseline exactly matches production section IDs and order for", len(rows), "queries.")
for group in ("R", "H"):
    ids = sorted(k for k in labels if k.startswith(group))
    print("\n", group, "cases", len(ids))
    for name in profiles:
        metrics = []
        for cutoff in (3, 12, 20):
            found = total = complete = 0
            for case in ids:
                anchors = labels[case]
                offered = {(r[1], r[2]) for r in ranked[case][name][:cutoff]}
                count = sum(a in offered for a in anchors)
                found += count
                total += len(anchors)
                complete += count == len(anchors)
            metrics.append(f"@{cutoff} anchors={found}/{total} complete={complete}/{len(ids)}")
        print(name, "; ".join(metrics))
if suppression_experiment:
    print("\nMetadata-only hits among top 3 / top 12 / top 20 (all 30 queries):")
    for name, (weight, suppressed) in profiles.items():
        totals = Counter()
        for row in rows:
            terms = query_terms(row["query"])
            if not terms:
                continue
            expr = " OR ".join('"' + term + '"' for term in terms)
            direct = {r[0] for r in db.execute(
                "SELECT rowid FROM section_search WHERE section_search MATCH ?",
                ("{heading body} : (" + expr + ")",))}
            hits = ranked[row["id"]][name]
            for cutoff in (3, 12, 20):
                totals[cutoff] += sum(h[0] not in direct for h in hits[:cutoff])
        print(name, dict(totals))
    for a, b in (("baseline", "no_suppression"), ("boost_suppressed", "boost_unsuppressed")):
        print(f"\nSuppression-only comparison: {a} vs {b}")
        for cutoff in (3, 12, 20, 50):
            changed = [row["id"] for row in rows
                       if [h[0] for h in ranked[row["id"]][a][:cutoff]] !=
                          [h[0] for h in ranked[row["id"]][b][:cutoff]]]
            print(f"@{cutoff} changed={len(changed)} cases={','.join(changed)}")
        for row in rows:
            left, right = ranked[row["id"]][a][:20], ranked[row["id"]][b][:20]
            added = [h for h in right if h[0] not in {x[0] for x in left}]
            removed = [h for h in left if h[0] not in {x[0] for x in right}]
            if added or removed:
                print(json.dumps({"id": row["id"], "added": [(h[1], h[2]) for h in added],
                                  "displaced": [(h[1], h[2]) for h in removed]}, ensure_ascii=False))
print("\nChanges in first three (paths and headings), compared with baseline:")
for row in rows:
    result = ranked[row["id"]]
    base = [(x[1], x[2]) for x in result["baseline"][:3]]
    for name in list(profiles)[1:]:
        current = [(x[1], x[2]) for x in result[name][:3]]
        if current != base:
            print(json.dumps({"id": row["id"], "profile": name, "base": base, "new": current}, ensure_ascii=False))
