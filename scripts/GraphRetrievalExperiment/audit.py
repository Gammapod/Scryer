"""Offline corpus-structure diagnostics; not a lore or disclosure validator."""
import json
import re
import sqlite3
import sys
from collections import defaultdict
from pathlib import Path

if len(sys.argv) != 2:
    raise SystemExit("Usage: audit.py PACKAGE")
db = sqlite3.connect(f"file:{Path(sys.argv[1]).resolve().as_posix()}?mode=ro", uri=True)
sections = list(db.execute("SELECT source_path,heading,body,title,aliases_json FROM sections"))
empty, short = [], []
aliases, titles = defaultdict(set), defaultdict(set)
for path, heading, body, title, raw_aliases in sections:
    prose = re.sub(r"(?m)^\s*#{1,6}\s+.*$", "", body)
    length = len(re.sub(r"[\s#*_|\-]", "", prose))
    if length < 40:
        short.append({"path": path, "heading": heading, "rough_chars": length})
    if length == 0:
        empty.append({"path": path, "heading": heading})
    titles[title.casefold()].add(path)
    for name in json.loads(raw_aliases):
        if name.strip():
            aliases[name.strip().casefold()].add(path)
shared = {name: sorted(paths) for name, paths in aliases.items() if len(paths) > 1}
cross = {name: sorted(paths | titles[name]) for name, paths in aliases.items()
         if name in titles and len(paths | titles[name]) > 1}
print(json.dumps({"section_count": len(sections), "empty_section_count": len(empty),
                  "empty_article_count": len({x["path"] for x in empty}),
                  "under_40_count": len(short), "shared_aliases": shared,
                  "alias_title_collisions": cross, "empty": empty, "under_40": short},
                 ensure_ascii=False, indent=2))
