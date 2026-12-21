"""Requires a usable desktop session and a prebuilt probe; does not capture pixels."""
import json
import pathlib
import subprocess
import unittest

DLL = pathlib.Path(__file__).parent / "bin/Debug/net10.0/AvaloniaProbe.dll"


class WindowHostChecks(unittest.TestCase):
    def test_window_host_shared_scenario_checkpoints(self):
        process = subprocess.run(
            ["dotnet", str(DLL), "--scenario"],
            input="start\nfinish\nscour\nopen\nquit\n",
            text=True, capture_output=True, timeout=30, check=True)
        reports = [json.loads(line) for line in process.stdout.splitlines()]
        self.assertEqual([r["checkpoint"] for r in reports],
                         ["ready", "running-provisional", "final", "record-choice", "record-open"])
        self.assertEqual(reports[1]["snapshot"]["Conversation"][-1]["Status"], "Provisional")
        self.assertEqual(reports[-1]["snapshot"]["Conversation"][-1]["ResponseId"], "Record")


if __name__ == "__main__":
    unittest.main()
