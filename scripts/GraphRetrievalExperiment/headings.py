"""Evaluate offline empty-parent substitution against both lexical and hierarchy ranking."""
import contextlib
import io
import json
import runpy
import sys
from pathlib import Path

if len(sys.argv) != 5:
    raise SystemExit("Usage: headings.py PACKAGE SEARCH_JSONL SEED_MD HOLDOUT_JSON")
with contextlib.redirect_stdout(io.StringIO()):
    env = runpy.run_path(str(Path(__file__).with_name("hierarchy.py")))
rows, labels, by_id, by_key = env["rows"], env["labels"], env["by_id"], env["by_key"]
assert all(isinstance(row.get("resolved_hits"), list) and
           isinstance(row.get("resolved_cleaned_hits"), list) for row in rows), "Export requires --resolve-headings"

output = []
for case in rows:
    resolved = dict(case, hits=case["resolved_hits"], cleaned_hits=case["resolved_cleaned_hits"])
    item = {"id": case["id"], "query": case["query"],
            "substitutions": [h for h in case["resolved_hits"] if h.get("resolved_from")]}
    for budget, chars, count in [("three", 10**9, 3), ("text6000", 6000, 50)]:
        strategies = {}
        for name, active, hierarchy in [
            ("lexical", case, False), ("lexical_resolved", resolved, False),
            ("hierarchy", case, True), ("hierarchy_resolved", resolved, True)
        ]:
            if hierarchy:
                selected, trace, used = env["run"](active, False, chars, count)
            else:
                selected, used = env["baseline"](active, chars, count)
                trace = [{"path": by_id[s][1], "heading": by_id[s][2]} for s in selected]
            strategies[name] = {"selected": trace, "text_chars": used}
            if case["id"] in labels:
                strategies[name]["anchor_positions"] = [
                    selected.index(by_key[a]) + 1 if by_key[a] in selected else None for a in labels[case["id"]]]
        item[budget] = strategies
    output.append(item)
print(json.dumps(output, ensure_ascii=False, indent=2))
