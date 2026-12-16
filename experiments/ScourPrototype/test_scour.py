import unittest
from scour import Record, Session, parse


class ScourChecks(unittest.TestCase):
    def ids(self, session, query):
        return [r.id for r in session.search(query)[0]]

    def test_prefix_and_phrase(self):
        s = Session(mode="plain")
        self.assertEqual(self.ids(s, "blue"), ["01", "02", "03"])
        self.assertEqual(self.ids(s, '"blue lantern"'), ["01", "02"])
        self.assertEqual(self.ids(s, "blue AND lantern -red"), ["01", "02"])
        self.assertEqual(self.ids(s, "blue lantern"), ["01", "02", "03"])

    def test_crowded_metadata_outranks_body_and_cap_is_not_guarantee(self):
        records = [Record(f"f{i:02}", f"note{i}.txt", "note", "sender", "amber cargo")
                   for i in range(12)]
        target = Record("z", "amber-cargo-17", "cargo notice", "sender", "amber cargo", True, "k")
        s = Session(records + [target])
        hits, more = s.search("amber cargo")
        self.assertEqual(hits[0].id, "z")
        self.assertTrue(more)
        self.assertEqual(len(hits), 10)
        # With thirteen equally good public names the ID tie-break still hides z.
        ties = [Record(f"a{i:02}", "amber-cargo", "note", "sender", "") for i in range(12)]
        self.assertNotIn("z", self.ids(Session(ties + [target]), "amber cargo"))

    def test_rank_specificity_field_precedence_and_stable_ties(self):
        records = [
            Record("p", "blueprint.txt", "note", "x", ""),
            Record("b", "other.txt", "note", "x", "blue"),
            Record("m", "other.txt", "blue", "x", ""),
            Record("n", "blue.txt", "note", "x", ""),
            Record("a", "blue.txt", "note", "x", ""),
        ]
        expected = ["a", "n", "m", "b", "p"]
        self.assertEqual(self.ids(Session(records), "blue"), expected)
        self.assertEqual(self.ids(Session(list(reversed(records))), "blue"), expected)
        self.assertEqual(self.ids(Session(records), "blue blue"), expected)

    def test_locked_body_does_not_affect_rank_or_exclusion_until_open(self):
        records = [Record("a", "bluebird.log", "note", "x", "blue", True, "k"),
                   Record("b", "bluebird.log", "note", "x", "other")]
        s = Session(records)
        self.assertEqual(self.ids(s, "blue"), ["a", "b"])
        self.assertEqual(self.ids(s, "blue -other"), ["a"])
        self.assertIsNone(s.open("a", "wrong"))
        self.assertEqual(self.ids(s, "blue"), ["a", "b"])
        self.assertEqual(s.open("a", "k"), "blue")
        # Exact body outranks prefix metadata after opening; no hidden scoring before.
        self.assertEqual(self.ids(s, "blue"), ["a", "b"])
        self.assertEqual(self.ids(s, "blue -blue"), [])
        self.assertEqual(self.ids(Session(records, "plain"), "blue"), ["a", "b"])

    def test_invisible_body_cannot_break_a_public_tie(self):
        records = [Record("a", "bluebird.log", "note", "x", ""),
                   Record("z", "bluebird.log", "note", "x", "blue", True, "k")]
        s = Session(records)
        self.assertEqual(self.ids(s, "blue"), ["a", "z"])
        self.assertEqual(self.ids(Session(records, "plain"), "blue"), ["z", "a"])
        self.assertEqual(s.open("z", "k"), "blue")
        self.assertEqual(self.ids(s, "blue"), ["z", "a"])

    def test_quoted_field_values_and_exclusions(self):
        records = [Record("a", "file.log", "Cargo dispute", "Port claims clerk", "alpha"),
                   Record("b", "other.log", "Cargo", "Port", "alpha")]
        s = Session(records)
        self.assertEqual(self.ids(s, 'type:"Cargo dispute" from:"Port claims clerk"'), ["a"])
        self.assertEqual(self.ids(s, 'type:cargo'), ["b"])
        self.assertEqual(self.ids(s, 'alpha -from:"Port claims clerk"'), ["b"])
        self.assertEqual(self.ids(s, 'type:"cargo  dispute"'), [])
        self.assertEqual(self.ids(s, '"cargo dispute"'), ["a"])

    def test_invalid_operator_and_quoted_field_syntax(self):
        for q in ('AND blue', 'blue AND', 'blue AND AND red', 'type:""',
                  'from:"unterminated', 'type:"x"junk', 'type:foo"bar"',
                  'type: "blue"', 'blue -', 'blue OR red', 'blue\\x'):
            with self.subTest(q=q), self.assertRaises(ValueError):
                parse(q)

    def test_public_fields_and_extension(self):
        s = Session()
        self.assertEqual(self.ids(s, "type:message from:south"), ["02"])
        self.assertEqual(self.ids(s, "*.log blue"), ["01", "03"])
        self.assertEqual(self.ids(s, "type:mess"), [])

    def test_locked_body_after_open_and_plain_comparison(self):
        s = Session()
        self.assertNotIn("02", self.ids(s, '"blue lantern"'))
        self.assertIn("02", self.ids(Session(mode="plain"), '"blue lantern"'))
        self.assertEqual(self.ids(s, "type:message"), ["02"])
        self.assertIsNone(s.open("02", "bad"))
        self.assertNotIn("02", self.ids(s, '"blue lantern"'))
        self.assertEqual(s.open("02", "tide"), "A blue lantern glows.\n")
        self.assertIn("02", self.ids(s, '"blue lantern"'))
        self.assertNotIn("02", self.ids(Session(), '"blue lantern"'))

    def test_exact_body_empty_and_found_only(self):
        s = Session()
        self.assertIsNone(s.open("01"))
        self.ids(s, "blue")
        self.assertEqual(s.open("01"), "Blue lantern in the rain.\n")
        self.ids(s, "empty")
        self.assertEqual(s.open("04"), "")

    def test_order_limit_and_no_pagination(self):
        s = Session(records=tuple(reversed(__import__("scour").RECORDS)))
        hits, more = s.search("common")
        self.assertEqual([r.id for r in hits], [str(i) for i in range(10, 20)])
        self.assertTrue(more)
        self.assertIsNone(s.open("20"))

    def test_invalid_and_ambiguity(self):
        for query in ("", "-blue", "blue OR red", '"unterminated', "type:", "foo*", '""'):
            with self.subTest(query=query), self.assertRaises(ValueError):
                parse(query)
        with self.assertRaises(ValueError):
            Session([Record("x", "a", "log", "a", ""), Record("x", "b", "log", "b", "")])
        s = Session([Record("a", "same.log", "log", "a", "one"),
                     Record("b", "same.log", "log", "b", "two")])
        self.assertEqual(self.ids(s, "*.log"), ["a", "b"])

    def test_field_boundaries_unicode_and_exclusion(self):
        s = Session([Record("x", "blue.log", "log", "lantern", "CAFÉ bluebird")])
        self.assertEqual(self.ids(s, '"blue lantern"'), [])
        self.assertEqual(self.ids(s, "café -lantern"), [])
        self.assertEqual(self.ids(s, "CAFÉ blue"), ["x"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
