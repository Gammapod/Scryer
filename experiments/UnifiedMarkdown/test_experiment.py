import unittest
import subprocess
import sys
from pathlib import Path

from experiment import DOCUMENTS, SIDECAR, InvalidFixture, compile_graph, parse_markdown


class SyntheticCatalogTests(unittest.TestCase):
    def test_command_rejects_external_inputs(self):
        result = subprocess.run(
            [sys.executable, "-B", str(Path(__file__).with_name("experiment.py")), "vault"],
            capture_output=True, text=True, check=False)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("accepts no arguments", result.stderr)

    def test_mixed_graph_and_metadata(self):
        docs, edges = compile_graph(DOCUMENTS, SIDECAR)
        self.assertEqual([("beacon", "letter"), ("letter", "beacon"), ("letter", "log"), ("harbor", "beacon")],
                         [(e[0], e[2]) for e in edges])
        self.assertEqual(docs["beacon"].kind, "knowledge")
        self.assertEqual(docs["letter"].kind, "record")
        self.assertIn(("type", "letter"), docs["letter"].metadata)
        self.assertEqual(edges[3][3], ("letter",))

    def test_exact_bodies(self):
        for body in ("unheaded", "# Heading\ntext\n", "\n\nbody\n\n", "no final LF",
                     "one\r\n\r\ntwo\r\n", "first\n---\nlast\n", ""):
            for newline in ("\n", "\r\n"):
                with self.subTest(body=body, newline=newline):
                    text = newline.join(("---", "id: sample", "scryer_kind: record", "---", "")) + body
                    self.assertEqual(parse_markdown(text).body, body)
        self.assertEqual(parse_markdown("---\nid: x\n---").body, "")

    def test_invalid_metadata_fails_closed(self):
        for text in ("---\nid: x\n", "---\nid: x\nscryer_kind: record\nscryer_kind: record\n---\nbody",
                     "---\nid: x\nscryer_kind:\n---\nbody", "---\nid: x\nscryer_kind: mystery\n---\n",
                     "---\nid: x\nscryer_kind: [record]\n---\n", "---\nid: x\nid: y\n---\n",
                     "---\ntype: record\n---\n", "---\nid: bad id\n---\n",
                     "---\nid: x\nscryer_kind : record\n---\n"):
            with self.subTest(text=text), self.assertRaises(InvalidFixture):
                parse_markdown(text)

    def test_duplicate_cross_kind_and_missing_endpoints_or_sources(self):
        duplicate = "---\nid: BEACON\nscryer_kind: record\n---\n"
        with self.assertRaises(InvalidFixture):
            compile_graph((*DOCUMENTS, duplicate), SIDECAR)
        for field in ("subject", "object", "sources"):
            edge = {"subject": "beacon", "predicate": "associated_with", "object": "letter", "sources": []}
            edge[field] = [{"article": "missing"}] if field == "sources" else "missing"
            with self.subTest(field=field), self.assertRaises(InvalidFixture):
                compile_graph(DOCUMENTS, {"version": 1, "relationships": [edge]})

    def test_invalid_sidecar_is_not_partially_compiled(self):
        good = SIDECAR["relationships"][0]
        for bad in ({"subject": "beacon", "predicate": "invalid type", "object": "letter", "sources": []},
                    {"subject": "beacon", "predicate": "related", "object": "letter", "sources": [{"article": "harbor", "heading": "H"}]},
                    {"subject": "beacon", "predicate": "related", "object": "", "sources": []}):
            with self.subTest(bad=bad), self.assertRaises(InvalidFixture):
                compile_graph(DOCUMENTS, {"version": 1, "relationships": [good, bad]})


if __name__ == "__main__":
    unittest.main()
