"""Desktop session required; captures synthetic window client visuals only."""
import json
import os
import pathlib
import struct
import subprocess
import unittest

DLL = pathlib.Path(__file__).parent / "bin/Debug/net10.0/AvaloniaProbe.dll"
ROOT = pathlib.Path(os.environ["USERPROFILE"]) / "AppData/Local/Temp/opencode"


class SyntheticCaptureChecks(unittest.TestCase):
    def test_theme_pair_and_invalid_or_duplicate_theme(self):
        result = subprocess.run(
            ["dotnet", str(DLL), "--scenario"],
            input="capture Phosphor\ncapture Amber\ncapture Amber\ncapture Other\nquit\n",
            text=True, capture_output=True, timeout=45, check=True)
        messages = [json.loads(line) for line in result.stdout.splitlines()]
        captures = [m for m in messages if m.get("checkpoint") == "capture"]
        self.assertEqual([(m["revision"], m["theme"]) for m in captures],
                         [(0, "Phosphor"), (0, "Amber")])
        self.assertEqual(len([m for m in messages if "error" in m]), 2)
        images = []
        for report in captures:
            path = pathlib.Path(report["path"]).resolve(strict=True)
            self.assertTrue(path.is_relative_to(ROOT.resolve()))
            self.assertEqual(path.name, f'revision-0-{report["theme"].lower()}.png')
            data = path.read_bytes()
            self.assertEqual(data[:8], b"\x89PNG\r\n\x1a\n")
            images.append(data)
        self.assertNotEqual(*images)

    def test_synthetic_capture_revisions_and_no_overwrite(self):
        result = subprocess.run(
            ["dotnet", str(DLL), "--scenario"],
            input="capture\nstart\ncapture\ncapture\nfinish\ncapture\nscour\ncapture\nopen\ncapture\nquit\n",
            text=True, capture_output=True, timeout=45, check=True)
        messages = [json.loads(line) for line in result.stdout.splitlines()]
        captures = [m for m in messages if m.get("checkpoint") == "capture"]
        self.assertEqual([m["revision"] for m in captures], [0, 3, 6, 9, 12])
        self.assertEqual(len([m for m in messages if "error" in m]), 1)
        images = []
        for report in captures:
            path = pathlib.Path(report["path"]).resolve(strict=True)
            self.assertTrue(path.is_relative_to(ROOT.resolve()))
            self.assertEqual(path.name, f'revision-{report["revision"]}.png')
            data = path.read_bytes()
            self.assertEqual(data[:8], b"\x89PNG\r\n\x1a\n")
            width, height = struct.unpack(">II", data[16:24])
            self.assertGreater(width, 100)
            self.assertGreater(height, 100)
            self.assertGreater(len(data), 1000)
            images.append(data)
        self.assertEqual(len(set(images)), 5)


if __name__ == "__main__":
    unittest.main()
