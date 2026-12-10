"""Exploratory coverage selector. No provider calls or production behavior.

Usage: coverage.py PACKAGE SEARCH_JSONL SEED_MD HOLDOUT_JSON
"""
import json
import math
import re
import sqlite3
import sys
from collections import Counter
from pathlib import Path

if len(sys.argv) != 5:
    raise SystemExit("Usage: coverage.py PACKAGE SEARCH_JSONL SEED_MD HOLDOUT_JSON")
db = sqlite3.connect(f"file:{Path(sys.argv[1]).resolve().as_posix()}?mode=ro", uri=True)
rows = [json.loads(s) for s in Path(sys.argv[2]).read_text(encoding="utf-8-sig").splitlines()]
holdout = json.loads(Path(sys.argv[4]).read_text(encoding="utf-8"))
seed_doc = Path(sys.argv[3]).read_text(encoding="utf-8")
sections = list(db.execute("SELECT id,source_path,heading,body,title,aliases_json FROM sections ORDER BY id"))
by_id = {r[0]: r for r in sections}
by_key = {(r[1], r[2]): r[0] for r in sections}
by_path = {}
for r in sections:
    by_path.setdefault(r[1], []).append(r)
def hit_id(hit):
    if "section_id" in hit:
        sid = hit["section_id"]
        assert sid in by_id and (by_id[sid][1], by_id[sid][2]) == (hit["path"], hit["heading"]), "Bad section ID"
        return sid
    matches = [r[0] for r in by_path[hit["path"]] if r[2] == hit["heading"]]
    if len(matches) != 1:
        raise ValueError("Search export lacks section IDs for an ambiguous heading; re-export.")
    return matches[0]
sem = list(db.execute("""SELECT e.subject_path,e.object_path,e.predicate,s.article_path,s.heading
    FROM semantic_relationships e LEFT JOIN semantic_relationship_sources s ON s.relationship_id=e.id
    ORDER BY e.id,s.source_order"""))
links = list(db.execute("""SELECT source_section_id,target_path,target_section_id FROM topic_links
    ORDER BY source_section_id,target_path"""))
labels = {}
for match in re.finditer(r"## (R\d+) — [^\n]+\n(.*?)(?=\n## R\d+|\Z)", seed_doc, re.S):
    case, body = match.groups()
    essential = body.split("**Essential evidence:**", 1)[1].split("**Optional evidence:**", 1)[0]
    anchors = []
    for line in essential.splitlines():
        paths = re.findall(r"`(Contents/[^`]+\.md)`", line)
        if not paths:
            continue
        heads = re.findall(r"`#{1,6}\s+([^`]+)`", line)
        if "unheaded body" in line:
            heads.append("(preamble)")
        anchors.extend((paths[0][len("Contents/"):], h) for h in heads)
    labels[case] = anchors
for case in holdout:
    if "anchors" in case:
        labels[case["id"]] = [tuple(a) for a in case["anchors"]]
assert sum(len(v) for k, v in labels.items() if k.startswith("R")) == 28
assert len({case["id"] for case in holdout}) == len(holdout), "Duplicate check case ID"
assert {r["id"] for r in rows} == {*(k for k in labels if k.startswith("R")), *(case["id"] for case in holdout), "V01"}
assert all(a in by_key and sum(r[2] == a[1] for r in by_path[a[0]]) == 1
           for anchors in labels.values() for a in anchors), "Missing or ambiguous labeled section"

stop = set("""what who where why how when the are does do is a an of and tell me about
they their them will go to in for did that this it its can as with which use would
could should from into what happens happen relationship between there whose""".split())
def tokens(text):
    return {t.casefold() for t in re.findall(r"[^\W_]+", text, re.UNICODE)
            if len(t) > 2 and t.casefold() not in stop}
section_tokens = {r[0]: tokens(r[2] + " " + r[3]) for r in sections}
frequency = Counter(t for group in section_tokens.values() for t in group)
def idf(t):
    return 1 + math.log((len(sections) + 1) / (frequency[t] + 1))
def utf16(text):
    return len(text.encode("utf-16-le")) // 2
def cost(sid):
    row = by_id[sid]
    return utf16(row[2]) + utf16(row[3]) + utf16(row[4])
def named(query):
    found = []
    for path, items in by_path.items():
        names = [items[0][4], *json.loads(items[0][5])]
        matches = [name for name in names if len(name) >= 4 and
                   re.search(r"(?<!\w)" + re.escape(name) + r"(?!\w)", query, re.I)]
        if matches:
            found.append((path, max(matches, key=len)))
    return sorted(found, key=lambda item: (-len(item[1]), item[0]))
def preferred(path):
    items = by_path[path]
    return next((x[0] for x in items if x[2].casefold() == "overview" and len(x[3].strip()) > 40),
                max(items, key=lambda x: len(x[3]))[0])

def candidates(case, graph):
    hits = [hit_id(h) for h in case["hits"]]
    rank = {sid: i + 1 for i, sid in enumerate(hits)}
    names = named(case["query"])
    seeds = list(dict.fromkeys([p for p, _ in names] + [by_id[s][1] for s in hits[:3]]))[:6]
    offers = {sid: {"lexical"} for sid in hits[:20]}
    for path, _ in names:
        offers.setdefault(preferred(path), set()).add("entity")
    graph_offers = {}
    if graph:
        def add(sid, reason, bridge):
            graph_offers.setdefault(sid, set()).add(reason)
            if bridge:
                graph_offers[sid].add("bridge")
        for subject, obj, predicate, source, heading in sem:
            if (subject in seeds or obj in seeds) and source and heading and (source, heading) in by_key:
                add(by_key[(source, heading)], "semantic", subject in seeds and obj in seeds)
        for source, target, target_id in links:
            if by_id[source][1] in seeds or target in seeds:
                bridge = by_id[source][1] in seeds and target in seeds
                add(source, "wiki", bridge)
                if target in by_path:
                    add(target_id or preferred(target), "wiki", bridge)
        query_terms = tokens(case["query"])
        # Bound the graph addition before evidence packing. Ties are stable.
        graph_rank = sorted(graph_offers, key=lambda sid: (
            -(2 * len(query_terms & section_tokens[sid]) + (3 if "bridge" in graph_offers[sid] else 0)),
            rank.get(sid, 9999), sid))
        for sid in graph_rank[:50]:
            offers.setdefault(sid, set()).update(graph_offers[sid])
    return hits, rank, names, offers

def pack(case, graph, char_limit, count_limit):
    hits, rank, names, offers = candidates(case, graph)
    query = tokens(case["query"])
    total_weight = sum(idf(t) for t in query) or 1
    candidate_names = {}
    for sid in offers:
        path = by_id[sid][1]
        text = by_id[sid][2] + " " + by_id[sid][3]
        candidate_names[sid] = {name.casefold() for p, name in names
                                if p == path or re.search(r"(?<!\w)" + re.escape(name) + r"(?!\w)", text, re.I)}
    selected, covered, covered_names, used = [], set(), set(), 0
    trace = []
    while len(selected) < count_limit:
        scored = []
        for sid, origins in offers.items():
            if sid in selected or used + cost(sid) > char_limit:
                continue
            term_gain = sum(idf(t) for t in (query & section_tokens[sid]) - covered) / total_weight
            name_gain = len(candidate_names[sid] - covered_names) / max(1, len({n.casefold() for _, n in names}))
            base = 1.0 / math.sqrt(rank[sid]) if sid in rank else 0.0
            bonus = 0.15 if "semantic" in origins else 0.0
            similarity = max((len(section_tokens[sid] & section_tokens[other]) /
                              max(1, len(section_tokens[sid] | section_tokens[other]))
                              for other in selected), default=0)
            score = 2 * term_gain + 1.25 * name_gain + base + bonus - 0.5 * similarity
            scored.append((score, -rank.get(sid, 9999), -sid, sid, term_gain, name_gain, similarity))
        if not scored:
            break
        score, _, _, sid, tg, ng, sim = max(scored)
        selected.append(sid)
        used += cost(sid)
        covered.update(query & section_tokens[sid])
        covered_names.update(candidate_names[sid])
        trace.append({"path": by_id[sid][1], "heading": by_id[sid][2],
                      "origins": sorted(offers[sid]), "lexical_rank": rank.get(sid),
                      "text_chars": cost(sid), "score": round(score, 4),
                      "new_term_coverage": round(tg, 4), "new_name_coverage": round(ng, 4),
                      "similarity_penalty_basis": round(sim, 4)})
    return selected, trace, used

def lexical(case, char_limit, count_limit, cleaned=False):
    result, used = [], 0
    for h in case["cleaned_hits" if cleaned else "hits"]:
        sid = hit_id(h)
        if len(result) >= count_limit:
            break
        if used + cost(sid) <= char_limit:
            result.append(sid)
            used += cost(sid)
    return result, used

def graph_slot(case, char_limit, count_limit):
    hits, ranks, names, offers = candidates(case, True)
    query = tokens(case["query"])
    expansion = [sid for sid, origins in offers.items() if origins - {"lexical"}]
    expansion.sort(key=lambda sid: (
        -(2 * len(query & section_tokens[sid]) + (3 if "bridge" in offers[sid] else 0) +
          (1 if sid in ranks else 0)), ranks.get(sid, 9999), sid))
    # Same two-lexical-plus-one-expansion policy as the three-section probe.
    order = hits[:2]
    next_graph = next((sid for sid in expansion if sid not in order), None)
    if next_graph is not None:
        order = order + [next_graph]
    order = list(dict.fromkeys(order + hits))
    selected, used = [], 0
    for sid in order:
        if len(selected) >= count_limit:
            break
        if used + cost(sid) <= char_limit:
            selected.append(sid)
            used += cost(sid)
    return selected, used

out = []
for case in rows:
    item = {"id": case["id"], "query": case["query"], "named": named(case["query"])}
    for budget, chars, count in [("three", 10**9, 3), ("text6000", 6000, 50)]:
        result = {}
        for strategy in ["lexical", "cleaned", "graph_slot", "coverage_no_graph", "coverage_graph"]:
            if strategy in ("lexical", "cleaned", "graph_slot"):
                selected, used = (graph_slot(case, chars, count) if strategy == "graph_slot"
                                  else lexical(case, chars, count, cleaned=strategy == "cleaned"))
                trace = [{"path": by_id[s][1], "heading": by_id[s][2], "text_chars": cost(s)} for s in selected]
            else:
                selected, trace, used = pack(case, strategy == "coverage_graph", chars, count)
            result[strategy] = {"selected": trace, "text_chars": used}
            if case["id"] in labels:
                result[strategy]["anchor_positions"] = [
                    selected.index(by_key[a]) + 1 if by_key[a] in selected else None for a in labels[case["id"]]]
        item[budget] = result
    if case["id"] in labels:
        item["anchors"] = labels[case["id"]]
    out.append(item)
print(json.dumps(out, ensure_ascii=False, indent=2))
