import unittest
from probe import PROMPT, validate


class GpuProbeChecks(unittest.TestCase):
    def setUp(self):
        self.log = ("using device Vulkan0 (GPU)\n"
                    "offloaded 25/25 layers to GPU\n"
                    "Vulkan0 model buffer size = 1040.82 MiB\n")

    def test_accepts_full_offload(self):
        self.assertIn("25/25", validate(self.log, "Vulkan0"))

    def test_rejects_missing_wrong_or_partial_device(self):
        for log in ("", self.log.replace("Vulkan0", "Vulkan1"),
                    self.log.replace("25/25", "0/25"),
                    self.log.replace("25/25", "24/25"),
                    self.log.replace("1040.82", "0.00")):
            with self.assertRaises(ValueError):
                validate(log, "Vulkan0")

    def test_fixture_is_fixed_synthetic(self):
        self.assertIn("blue bell", PROMPT)
        self.assertIn("north tower", PROMPT)


if __name__ == "__main__":
    unittest.main()
