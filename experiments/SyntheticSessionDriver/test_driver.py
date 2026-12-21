"""Offline process-level checks; build the driver before running."""
import json
import pathlib
import subprocess
import unittest

DLL = pathlib.Path(__file__).parent / "bin/Debug/net10.0/SyntheticSessionDriver.dll"


class DriverChecks(unittest.TestCase):
    def test_named_checkpoints_and_record_lifecycle(self):
        result = subprocess.run(
            ["dotnet", str(DLL)], input="start\nfinish\nscour\nopen\nquit\n",
            text=True, capture_output=True, timeout=30, check=True)
        reports = [json.loads(line) for line in result.stdout.splitlines()]
        self.assertEqual([r["checkpoint"] for r in reports],
                         ["ready", "running-provisional", "final", "record-choice", "record-open"])
        ready, running, final, choice, opened = [r["snapshot"] for r in reports]
        self.assertEqual(ready["Activity"], "Ready")
        self.assertEqual(running["Activity"], "Searching")
        self.assertEqual(running["Conversation"][-1]["Status"], "Provisional")
        self.assertEqual(final["Activity"], "Ready")
        self.assertEqual(final["Conversation"][-1]["Text"], "Synthetic final answer.")
        self.assertIsNotNone(choice["RecordSearch"]["MenuId"])
        self.assertIsNone(opened["RecordSearch"])
        expected = "\n\n".join(
            f"SYNTHETIC TEST DOCUMENT — paragraph {n:02d}.\n"
            "This sample text exists only to exercise document layout and scrolling. "
            "It contains no setting information, source material, or provider output."
            for n in range(1, 33)) + "\n"
        self.assertEqual(opened["Conversation"][-1]["Text"], expected)
        self.assertFalse(any("SYNTHETIC TEST DOCUMENT" in line["Text"]
                             for line in choice["Conversation"]))

    def test_invalid_sequence_recovers(self):
        result = subprocess.run(
            ["dotnet", str(DLL)], input="open\nfinish\nsnapshot\nquit\n",
            text=True, capture_output=True, timeout=30, check=True)
        reports = [json.loads(line) for line in result.stdout.splitlines()]
        self.assertIn("error", reports[1])
        self.assertIn("error", reports[2])
        self.assertEqual(reports[3]["snapshot"]["Activity"], "Ready")


if __name__ == "__main__":
    unittest.main()
