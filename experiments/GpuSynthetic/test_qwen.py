import unittest
from unittest.mock import patch
from types import SimpleNamespace
from qwen import build_command, completion_payload, run, SELECTION_SCHEMA, SYNTHESIS_SCHEMA


class QwenChecks(unittest.TestCase):
    def test_explicit_device_and_stage(self):
        for device, stage in (("none", "selection"), ("Vulkan0", "other")):
            with self.assertRaises(ValueError):
                build_command("exe", "model", device, stage)

    def test_constrained_gpu_command_is_fixed_and_separate(self):
        selection = build_command("exe", "model", "Vulkan0", "selection")
        synthesis = build_command("exe", "model", "Vulkan0", "synthesis")
        for cmd in (selection, synthesis):
            self.assertEqual("99", cmd[cmd.index("-ngl") + 1])
            self.assertEqual("off", cmd[cmd.index("--fit") + 1])
            self.assertEqual("off", cmd[cmd.index("--reasoning") + 1])
            self.assertIn("--json-schema", cmd)
        self.assertNotEqual(selection[-1], synthesis[-1])
        self.assertEqual(["handles"], SELECTION_SCHEMA["required"])
        self.assertIn("sufficient_evidence", SYNTHESIS_SCHEMA["required"])

    def test_only_exact_cli_trailer_removed(self):
        self.assertEqual('{"handles":[]}', completion_payload('{"handles":[]} [end of text]\n\n'))
        self.assertEqual('{"handles":[]} trailing', completion_payload('{"handles":[]} trailing'))

    @patch("qwen.subprocess.run")
    def test_failed_or_unverified_device_withholds_output(self, process):
        for rc, log in ((1, "failed"), (0, "offloaded 0/33 layers to GPU")):
            process.return_value = SimpleNamespace(returncode=rc, stderr=log,
                                                    stdout='{"handles":["K1"]}')
            result = run("exe", "model", "Vulkan0", "selection")
            self.assertNotIn("output", result)
            self.assertNotEqual("completed", result["status"])

    @patch("qwen.subprocess.run")
    def test_verified_device_validates_cli_payload(self, process):
        process.return_value = SimpleNamespace(
            returncode=0, stdout='{"handles":["K1"]} [end of text]',
            stderr="using device Vulkan0 (GPU)\noffloaded 33/33 layers to GPU\n"
                   "Vulkan0 model buffer size = 2571.63 MiB")
        result = run("exe", "model", "Vulkan0", "selection")
        self.assertEqual("mechanical checks pass", result["mechanical"])
        self.assertEqual('{"handles":["K1"]}', result["output"])


if __name__ == "__main__":
    unittest.main()
