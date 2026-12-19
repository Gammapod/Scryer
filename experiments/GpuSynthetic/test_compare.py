import unittest
from compare import inspect, verify_cpu


class CompareChecks(unittest.TestCase):
    def test_cpu_rejects_missing_or_nonzero_offload(self):
        self.assertIn("0/25", verify_cpu("offloaded 0/25 layers to GPU"))
        for log in ("", "offloaded 1/25 layers to GPU",
                    "using device Vulkan0 (GPU)\noffloaded 0/25 layers to GPU"):
            with self.assertRaises(ValueError):
                verify_cpu(log)

    def test_selection_schema_and_handle_validation(self):
        self.assertEqual("mechanical checks pass", inspect("selection", '{"handles":["K1"]}'))
        for raw in ('{"handles":["K1","K1"]}', '{"handles":["K9"]}',
                    '{"handles":["K1"],"extra":1}', 'text {"handles":["K1"]}',
                    '{"handles":[],"handles":["K1"]}'):
            self.assertNotEqual("mechanical checks pass", inspect("selection", raw))

    def test_synthesis_schema_and_evidence_validation(self):
        self.assertEqual("mechanical checks pass", inspect("synthesis",
            '{"entry":"The cable frayed.","evidence_ids":[1],"sufficient_evidence":true}'))
        for raw in ('{"entry":"x","evidence_ids":[3],"sufficient_evidence":true}',
                    '{"entry":"","evidence_ids":[1],"sufficient_evidence":true}',
                    '{"entry":"x","evidence_ids":[true],"sufficient_evidence":true}',
                    '{"entry":"x","evidence_ids":[1],"sufficient_evidence":"true"}'):
            self.assertNotEqual("mechanical checks pass", inspect("synthesis", raw))


if __name__ == "__main__":
    unittest.main()
