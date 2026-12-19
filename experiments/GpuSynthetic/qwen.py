"""Two fixed synthetic tasks with Qwen-style nonthinking and JSON constraints."""
import argparse
import json
import re
import subprocess
import sys
import time

from compare import SELECTION, SYNTHESIS, inspect
from probe import validate

SELECTION_SCHEMA = {
    "type": "object", "properties": {
        "handles": {"type": "array", "items": {"type": "string"},
                    "maxItems": 3}},
    "required": ["handles"], "additionalProperties": False,
}
SYNTHESIS_SCHEMA = {
    "type": "object", "properties": {
        "entry": {"type": "string"},
        "evidence_ids": {"type": "array", "items": {"type": "integer"}},
        "sufficient_evidence": {"type": "boolean"}},
    "required": ["entry", "evidence_ids", "sufficient_evidence"],
    "additionalProperties": False,
}


def completion_payload(stdout):
    """Remove only llama-completion's literal end-of-text display trailer."""
    text = stdout.strip()
    suffix = " [end of text]"
    return text[:-len(suffix)] if text.endswith(suffix) else text


def build_command(exe, model, device, stage):
    if not re.fullmatch(r"Vulkan\d+", device):
        raise ValueError("explicit Vulkan device required")
    if stage not in ("selection", "synthesis"):
        raise ValueError("unknown stage")
    schema = SELECTION_SCHEMA if stage == "selection" else SYNTHESIS_SCHEMA
    return [exe, "-m", model, "--device", device, "-ngl", "99", "--fit", "off",
            "-c", "2048", "-b", "128", "-ub", "128", "-t", "4", "-tb", "4",
            "-n", "256", "--temp", "0.7", "--top-p", "0.8", "--top-k", "20",
            "--min-p", "0", "--presence-penalty", "1.5", "--repeat-penalty", "1.0",
            "--seed", "42", "--jinja", "--reasoning", "off", "--conversation",
            "--single-turn", "--no-display-prompt", "--json-schema",
            json.dumps(schema, separators=(",", ":")), "--perf", "-v", "-p",
            SELECTION if stage == "selection" else SYNTHESIS]


def run(exe, model, device, stage):
    start = time.monotonic()
    try:
        proc = subprocess.run(build_command(exe, model, device, stage),
                              capture_output=True, text=True, encoding="utf-8",
                              errors="replace", timeout=300)
    except (OSError, subprocess.TimeoutExpired) as exc:
        return {"status": "process failed", "error": type(exc).__name__,
                "wall_s": round(time.monotonic() - start, 3)}
    result = {"wall_s": round(time.monotonic() - start, 3), "exit": proc.returncode}
    if proc.returncode:
        # Inputs are fixed synthetic fixtures; diagnostics may still expose local paths.
        result.update(status="backend failed", diagnostics=proc.stderr[-4000:])
        return result
    try:
        result["offload"] = validate(proc.stderr, device)
    except ValueError as exc:
        result.update(status="device verification failed", error=str(exc))
        return result
    result.update(status="completed", raw_output=proc.stdout.strip(),
                  output=completion_payload(proc.stdout),
                  mechanical=inspect(stage, completion_payload(proc.stdout)))
    result["metrics"] = [line for line in proc.stderr.splitlines()
                         if any(s in line for s in ("using device ", "model buffer size",
                            "KV buffer size", "RS buffer size", "compute buffer size =",
                            "load time =", "prompt eval time =", "eval time =",
                            "chat template example:", "sampler params:"))]
    # Capture the backend's example of its applied template, not the actual prompt.
    match = re.search(r"chat template example:\s*(.*?)\n[^\n]*system_info:", proc.stderr, re.S)
    result["template_example"] = match.group(1).strip() if match else "unavailable"
    return result


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--backend", required=True)
    p.add_argument("--model", required=True)
    p.add_argument("--device", required=True)
    p.add_argument("--output", required=True, help="new results file; never overwritten")
    args = p.parse_args()
    if not re.fullmatch(r"Vulkan\d+", args.device):
        p.error("explicit Vulkan device required")
    with open(args.output, "x", encoding="utf-8") as output:
        results = {}
        for stage in ("selection", "synthesis"):
            print("Running " + stage, flush=True)
            results[stage] = run(args.backend, args.model, args.device, stage)
        json.dump(results, output, indent=2, ensure_ascii=False)
        output.write("\n")
    return 0 if all(r["status"] == "completed" and
                    r["mechanical"] == "mechanical checks pass"
                    for r in results.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
