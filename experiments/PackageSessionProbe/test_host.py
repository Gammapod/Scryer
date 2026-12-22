"""Requires a usable desktop session and a prebuilt PackageSessionProbe."""
import json
import pathlib
import subprocess
import unittest

DLL = pathlib.Path(__file__).parent / "bin/Debug/net10.0/PackageSessionProbe.dll"


class PackageSessionHostChecks(unittest.TestCase):
    def test_offline_host(self):
        process = subprocess.run(
            ["dotnet", str(DLL), "--check"],
            text=True, capture_output=True, timeout=45, check=True)
        reports = [json.loads(line)["checkpoint"] for line in process.stdout.splitlines()]
        self.assertEqual(reports, ["ready", "action", "error", "closing-with-work", "drained"])

    def test_startup_failure_releases_host(self):
        process = subprocess.run(
            ["dotnet", str(DLL), "--check-startup-failure"],
            text=True, capture_output=True, timeout=45)
        self.assertNotEqual(process.returncode, 0)
        self.assertIn("Synthetic startup failure.", process.stderr)
        reports = [json.loads(line)["checkpoint"] for line in process.stdout.splitlines()]
        self.assertEqual(reports, ["startup-cleaned"])


if __name__ == "__main__":
    unittest.main()
