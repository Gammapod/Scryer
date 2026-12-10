"""Experimental title/alias -> section -> body hierarchy.

Usage: hierarchy.py PACKAGE SEARCH_JSONL SEED_MD HOLDOUT_JSON
Reuses the coverage probe's input validation and candidate generation.
"""
import contextlib
import io
import json
import math
import re
import runpy
import sys
from pathlib import Path

if len(sys.argv) != 5:
    raise SystemExit("Usage: hierarchy.py PACKAGE SEARCH_JSONL SEED_MD HOLDOUT_JSON")
with contextlib.redirect_stdout(io.StringIO()):
    env = runpy.run_path(str(Path(__file__).with_name("coverage.py")))

rows = env["rows"]
labels = env["labels"]
by_id = env["by_id"]
by_key = env["by_key"]
by_path = env["by_path"]
tokens = env["tokens"]
idf = env["idf"]
cost = env["cost"]
preferred = env["preferred"]
base_candidates = env["candidates"]
section_tokens = env["section_tokens"]
baseline = env["lexical"]
slot = env["graph_slot"]

def substantive(sid):
    text = re.sub(r"(?m)^\s*#{1,6}\s+.*$", "", by_id[sid][3])
    return len(re.sub(r"[\s#*_|\-]", "", text)) >= 40

def run(case, graph, char_limit, count_limit):
    hits, ranks, names, offers = base_candidates(case, graph)
    # A title identifies an article, not automatically a specific section.
    # Consider up to eight substantive sections per matched article, ordered by
    # current lexical rank; always include its substantive overview if present.
    for path, _ in names:
        choices = [r[0] for r in by_path[path] if substantive(r[0])]
        choices.sort(key=lambda sid: (ranks.get(sid, 9999), sid))
        overview = preferred(path)
        if overview in choices:
            choices.remove(overview)
            choices.insert(0, overview)
        for sid in choices[:8]:
            offers.setdefault(sid, set()).add("entity-article")
    # Bare article headings can identify an article but cannot supply evidence.
    # Offer the same article's substantive overview as a replacement candidate.
    for sid in hits[:10]:
        if not substantive(sid):
            replacement = preferred(by_id[sid][1])
            if substantive(replacement):
                offers.setdefault(replacement, set()).add("heading-replacement")
    query = tokens(case["query"])
    total_weight = sum(idf(t) for t in query) or 1
    name_paths = {path for path, _ in names}
    # Shared aliases remain ambiguous: identifying one matching article does
    # not mark other matching articles as covered.
    selected, covered_terms, covered_paths, used, trace = [], set(), set(), 0, []
    while len(selected) < count_limit:
        scored = []
        for sid, origins in offers.items():
            if sid in selected or not substantive(sid) or used + cost(sid) > char_limit:
                continue
            path, heading = by_id[sid][1], by_id[sid][2]
            body_gain = sum(idf(t) for t in (query & section_tokens[sid]) - covered_terms) / total_weight
            heading_gain = sum(idf(t) for t in query & tokens(heading)) / total_weight
            entity_gain = 1 if path in name_paths and path not in covered_paths else 0
            lexical = 1 / math.sqrt(ranks[sid]) if sid in ranks else 0
            overview = 1 if path in name_paths and preferred(path) == sid else 0
            similarity = max((len(section_tokens[sid] & section_tokens[other]) /
                              max(1, len(section_tokens[sid] | section_tokens[other]))
                              for other in selected), default=0)
            score = lexical + 1.0 * entity_gain + 0.25 * overview + 0.6 * heading_gain + 0.4 * body_gain - 0.3 * similarity
            if graph and "semantic" in origins:
                score += 0.15
            scored.append((score, -ranks.get(sid, 9999), -sid, sid, entity_gain, heading_gain, body_gain))
        if not scored:
            break
        score, _, _, sid, eg, hg, bg = max(scored)
        selected.append(sid)
        used += cost(sid)
        covered_paths.add(by_id[sid][1])
        covered_terms.update(query & section_tokens[sid])
        trace.append({"path": by_id[sid][1], "heading": by_id[sid][2], "origins": sorted(offers[sid]),
                      "lexical_rank": ranks.get(sid), "score": round(score, 4),
                      "new_entity_article": eg, "heading_match": round(hg, 4),
                      "new_body_term_coverage": round(bg, 4), "text_chars": cost(sid)})
    return selected, trace, used

output = []
for case in rows:
    item = {"id": case["id"], "query": case["query"], "named": env["named"](case["query"])}
    for budget, chars, count in [("three", 10**9, 3), ("text6000", 6000, 50)]:
        strategies = {}
        for label in ["lexical", "cleaned", "graph_slot", "hierarchy_no_graph", "hierarchy_graph"]:
            if label in ("lexical", "cleaned", "graph_slot"):
                ids, used = slot(case, chars, count) if label == "graph_slot" else baseline(
                    case, chars, count, cleaned=label == "cleaned")
                trace = [{"path": by_id[s][1], "heading": by_id[s][2], "text_chars": cost(s)} for s in ids]
            else:
                ids, trace, used = run(case, label == "hierarchy_graph", chars, count)
            strategies[label] = {"selected": trace, "text_chars": used}
            if case["id"] in labels:
                strategies[label]["anchor_positions"] = [
                    ids.index(by_key[a]) + 1 if by_key[a] in ids else None for a in labels[case["id"]]]
        item[budget] = strategies
    output.append(item)
print(json.dumps(output, ensure_ascii=False, indent=2))
