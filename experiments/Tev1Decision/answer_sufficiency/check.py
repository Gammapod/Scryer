"""Offline synthetic answer-sufficiency fixture checks and prediction scoring.

Run: python experiments/Tev1Decision/answer_sufficiency/check.py
     python experiments/Tev1Decision/answer_sufficiency/check.py --self-test
     python experiments/Tev1Decision/answer_sufficiency/check.py --predictions PATH

PATH is a JSON object mapping every case ID to sufficient, insufficient, or
indeterminate. No model is invoked. Labels evaluate whether the answer addresses
the query, not factual correctness, grounding, or general answer quality.
Expected labels are provisional human judgments, not independent verification.
"""

import argparse
import json
from pathlib import Path
import sys
import unittest

LABELS = frozenset(("sufficient", "insufficient", "indeterminate"))
CATEGORIES = frozenset(("complete", "partial", "wrong_aspect", "uncertainty",
                        "unsupported_claim", "ambiguity"))
FIXTURE = Path(__file__).with_name("cases.json")


def validate(cases):
    if not isinstance(cases, list) or not cases:
        raise ValueError("fixture must be a nonempty array")
    ids = set()
    categories = set()
    for case in cases:
        if not isinstance(case, dict):
            raise ValueError("each case must be an object")
        for field in ("id", "category", "query", "answer", "expected", "reason"):
            if not isinstance(case.get(field), str) or not case[field].strip():
                raise ValueError(f"missing or empty {field}")
        if case["id"] in ids:
            raise ValueError(f"duplicate case id: {case['id']}")
        if case["category"] not in CATEGORIES or case["expected"] not in LABELS:
            raise ValueError(f"invalid category or label: {case['id']}")
        if "unresolved" in case and (not isinstance(case["unresolved"], str)
                                     or not case["unresolved"].strip()):
            raise ValueError(f"invalid unresolved note: {case['id']}")
        ids.add(case["id"])
        categories.add(case["category"])
    if categories != CATEGORIES:
        raise ValueError(f"missing categories: {sorted(CATEGORIES - categories)}")
    return cases


def score(cases, predictions):
    if not isinstance(predictions, dict):
        raise ValueError("predictions must be an object mapping IDs to labels")
    expected_ids = {case["id"] for case in cases}
    if set(predictions) != expected_ids:
        raise ValueError(f"prediction IDs differ: missing={sorted(expected_ids - set(predictions))}; "
                         f"extra={sorted(set(predictions) - expected_ids)}")
    for key, label in predictions.items():
        if not isinstance(label, str) or label not in LABELS:
            raise ValueError(f"invalid prediction for {key}: {label!r}")
    return [(case["id"], case["expected"], predictions[case["id"]])
            for case in cases]


def load_json(path):
    # Reject duplicate keys rather than silently accepting an overwritten label.
    def unique(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError(f"duplicate JSON key: {key}")
            result[key] = value
        return result
    with open(path, encoding="utf-8") as stream:
        return json.load(stream, object_pairs_hook=unique)


class OfflineChecks(unittest.TestCase):
    def setUp(self):
        self.cases = validate(load_json(FIXTURE))
        self.predictions = {case["id"]: case["expected"] for case in self.cases}

    def test_fixture_categories_and_all_labels(self):
        self.assertEqual({case["expected"] for case in self.cases}, LABELS)
        self.assertTrue(any(case.get("unresolved") for case in self.cases))

    def test_perfect_and_wrong_predictions(self):
        self.assertTrue(all(expected == actual for _, expected, actual in
                            score(self.cases, self.predictions)))
        self.predictions[self.cases[0]["id"]] = "indeterminate"
        self.assertEqual(sum(expected != actual for _, expected, actual in
                             score(self.cases, self.predictions)), 1)

    def test_reject_missing_extra_and_invalid_predictions(self):
        for bad in ({}, {**self.predictions, "extra": "sufficient"},
                    {**self.predictions, self.cases[0]["id"]: "maybe"}):
            with self.assertRaises(ValueError):
                score(self.cases, bad)

    def test_reject_duplicate_ids(self):
        with self.assertRaises(ValueError):
            validate(self.cases + [self.cases[0]])

    def test_reject_duplicate_json_keys(self):
        from io import StringIO
        from unittest.mock import patch
        with patch("builtins.open", return_value=StringIO('{"x": 1, "x": 2}')):
            with self.assertRaises(ValueError):
                load_json("unused")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--predictions", type=Path)
    args = parser.parse_args()
    if args.self_test:
        if args.predictions:
            parser.error("--self-test and --predictions cannot be combined")
        return 0 if unittest.TextTestRunner().run(
            unittest.defaultTestLoader.loadTestsFromTestCase(OfflineChecks)).wasSuccessful() else 1
    try:
        cases = validate(load_json(FIXTURE))
        print(f"Validated {len(cases)} synthetic cases; labels are provisional, not grounding judgments.")
        if args.predictions:
            rows = score(cases, load_json(args.predictions))
            for case_id, expected, actual in rows:
                print(f"{case_id}: expected={expected} predicted={actual} "
                      f"{'match' if expected == actual else 'MISMATCH'}")
            print(f"Agreement: {sum(e == a for _, e, a in rows)}/{len(rows)}")
        return 0
    except (ValueError, OSError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
