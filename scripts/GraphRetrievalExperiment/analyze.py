"""Offline prototype: compare lexical candidates with bounded graph expansion.

Run the companion .NET project first to produce search.jsonl, then:
    python scripts/GraphRetrievalExperiment/analyze.py PACKAGE SEARCH_JSONL EVALUATION_MD

This is an experiment, not Scryer's production search. Output contains corpus metadata.
"""
import json
import re
import sqlite3
import sys
from pathlib import Path

if len(sys.argv) != 4:
    raise SystemExit("Usage: analyze.py PACKAGE SEARCH_JSONL EVALUATION_MD")
db = sqlite3.connect(f"file:{Path(sys.argv[1]).resolve().as_posix()}?mode=ro", uri=True)
doc = Path(sys.argv[3]).read_text(encoding="utf-8")
rows = [json.loads(line) for line in Path(sys.argv[2]).read_text(encoding="utf-8-sig").splitlines()]
sections = list(db.execute("SELECT id,source_path,heading,body,title,aliases_json FROM sections ORDER BY id"))
by_id = {r[0]: r for r in sections}
by_key = {(r[1], r[2]): r[0] for r in sections}
by_path = {}
for row in sections:
    by_path.setdefault(row[1], []).append(row)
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
links = list(db.execute("""SELECT source_section_id,target_path,target_section_id
    FROM topic_links ORDER BY source_section_id,target_path"""))

labels = {}
for match in re.finditer(r"## (R\d+) — [^\n]+\n(.*?)(?=\n## R\d+|\Z)", doc, re.S):
    case, body = match.groups()
    essential = body.split("**Essential evidence:**", 1)[1].split("**Optional evidence:**", 1)[0]
    anchors = []
    for line in essential.splitlines():
        paths = re.findall(r"`(Contents/[^`]+\.md)`", line)
        if not paths:
            continue
        path = paths[0][len("Contents/"):]
        heads = re.findall(r"`#{1,6}\s+([^`]+)`", line)
        if "unheaded body" in line:
            heads.append("(preamble)")
        anchors.extend((path, head) for head in heads)
    labels[case] = anchors
assert len(labels) == 16 and sum(map(len, labels.values())) == 28
assert all(a in by_key for group in labels.values() for a in group), "Package does not match labeled sections"
assert all(sum(1 for row in by_path[a[0]] if row[2] == a[1]) == 1
           for group in labels.values() for a in group), "Ambiguous labeled section"
assert len(rows) == 17 and {r["id"] for r in rows} == {*labels, "V01"}, "Unexpected search export"

stop = set("what who where why how when the are does do is a an of and tell me about they their them will go to in for did that this it its can as not with which how what become use".split())

def terms(text):
    return {t.casefold() for t in re.findall(r"[^\W_]+", text, re.UNICODE) if len(t) > 2 and t.casefold() not in stop}

def mentions(query):
    """Exact whole title/alias matches, including all ambiguous matches."""
    found = []
    for path, items in by_path.items():
        row = items[0]
        names = [row[4], *json.loads(row[5])]
        matches = [name for name in names if len(name) >= 4 and re.search(
            r"(?<!\w)" + re.escape(name) + r"(?!\w)", query, re.I)]
        if matches:
            found.append((path, max(matches, key=len)))
    return sorted(found, key=lambda x: (-len(x[1]), x[0]))

def preferred(path):
    """A bounded title hit should lead to substantive text, not an empty heading."""
    rows = by_path[path]
    for row in rows:
        if row[2].casefold() == "overview" and len(row[3].strip()) > 40:
            return row[0]
    return max(rows, key=lambda row: len(row[3]))[0]

def run(case, use_sem, use_wiki, keep=10, limit=20):
    hits = [(h["path"], h["heading"]) for h in case["hits"]]
    hitids = [hit_id(h) for h in case["hits"]]
    ranks = {sid: i for i, sid in enumerate(hitids, 1)}
    named = mentions(case["query"])
    seeds = list(dict.fromkeys([p for p, _ in named] + [p for p, _ in hits[:3]]))[:6]
    candidates = {}
    def offer(sid, reason, bridge=0):
        row = by_id[sid]
        overlap = len(terms(case["query"]) & terms(row[2] + " " + row[3]))
        # Explicitly heuristic; never interpret this score as a probability.
        score = 3 * bridge + 2 * overlap + (1 if sid in ranks else 0)
        old = candidates.get(sid)
        if old is None or score > old[0]:
            candidates[sid] = (score, reason)
    for path, name in named:
        offer(preferred(path), "named article: " + name)
    if use_sem:
        for subject, obj, pred, source, heading in sem:
            if subject not in seeds and obj not in seeds:
                continue
            if source is not None and heading is not None and (source, heading) in by_key:
                offer(by_key[(source, heading)], "semantic source: " + pred,
                      int(subject in seeds and obj in seeds))
    if use_wiki:
        for source_id, target, target_id in links:
            source = by_id[source_id][1]
            if source in seeds or target in seeds:
                # The linking prose is evidence; the link itself is only navigation.
                offer(source_id, "wiki source", int(source in seeds and target in seeds))
                if target in by_path:
                    offer(target_id if target_id else preferred(target), "wiki target",
                          int(source in seeds and target in seeds))
    ranked = sorted(candidates, key=lambda sid: (-candidates[sid][0], ranks.get(sid, 9999), sid))
    # Preserve lexical slots, reserve remaining slots for ranked expansion,
    # then fill any unused slots lexically.
    chosen = list(hitids[:keep])
    reasons = {sid: "lexical" for sid in chosen}
    for sid in ranked:
        if len(chosen) >= limit:
            break
        if sid not in reasons:
            chosen.append(sid)
            reasons[sid] = candidates[sid][1]
    for sid in hitids[keep:]:
        if len(chosen) >= limit:
            break
        if sid not in reasons:
            chosen.append(sid)
            reasons[sid] = "lexical"
    return hits, named, seeds, chosen, reasons, len(candidates)

results = []
for case in rows:
    hits = [(h["path"], h["heading"]) for h in case["hits"]]
    case_result = {"id": case["id"], "query": case["query"], "lexical_top3": hits[:3]}
    for label, semantic, wiki in [("entity_only", False, False), ("semantic", True, False), ("semantic_wiki", True, True)]:
        _, named, seeds, chosen, reasons, candidate_count = run(case, semantic, wiki)
        case_result[label] = {
            "named": named, "seeds": seeds, "graph_candidate_count": candidate_count,
            "chosen": [{"path": by_id[s][1], "heading": by_id[s][2], "reason": reasons[s]} for s in chosen],
        }
        if case["id"] in labels:
            case_result[label]["anchor_positions"] = [
                chosen.index(by_key[a]) + 1 if by_key[a] in chosen else None for a in labels[case["id"]]]
        _, _, _, small, small_reasons, _ = run(case, semantic, wiki, keep=2, limit=3)
        case_result[label]["top3"] = [
            {"path": by_id[s][1], "heading": by_id[s][2], "reason": small_reasons[s]} for s in small]
        if case["id"] in labels:
            case_result[label]["top3_anchor_positions"] = [
                small.index(by_key[a]) + 1 if by_key[a] in small else None for a in labels[case["id"]]]
    cleaned = [(h["path"], h["heading"]) for h in case["cleaned_hits"][:3]]
    case_result["cleaned_query"] = case["cleaned_query"]
    case_result["cleaned_top3"] = cleaned
    if case["id"] in labels:
        case_result["lexical_anchor_positions"] = [
            hits.index(a) + 1 if a in hits[:20] else None for a in labels[case["id"]]]
        case_result["anchors"] = labels[case["id"]]
        case_result["lexical_top3_anchor_positions"] = [
            hits.index(a) + 1 if a in hits[:3] else None for a in labels[case["id"]]]
        case_result["cleaned_top3_anchor_positions"] = [
            cleaned.index(a) + 1 if a in cleaned else None for a in labels[case["id"]]]
    results.append(case_result)
print(json.dumps(results, ensure_ascii=False, indent=2))
