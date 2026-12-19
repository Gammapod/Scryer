"""Isolated synthetic llama.cpp GPU probe; never reads Scryer data."""
import argparse
import re
import subprocess
import sys
import time

PROMPT = ("Evidence: The blue bell is in the north tower. The red bell is in "
          "the east tower. Question: Where is the blue bell? Answer briefly "
          "using only the evidence.")


def validate(log, device):
    """Reject output unless the backend reports the selected GPU and full offload."""
    if not re.search(r"using device " + re.escape(device) + r"\s+\(", log):
        raise ValueError("selected device not reported")
    match = re.search(r"offloaded (\d+)/(\d+) layers to GPU", log)
    if not match or int(match[1]) == 0 or match[1] != match[2]:
        raise ValueError("full GPU layer offload not reported")
    if not re.search(re.escape(device) + r" model buffer size\s*=\s*[1-9]", log):
        raise ValueError("GPU model buffer not reported")
    return match.group(0)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--backend", required=True, help="path to llama-completion executable")
    parser.add_argument("--model", required=True, help="path to a local GGUF")
    parser.add_argument("--device", required=True, help="explicit device from --list-devices")
    args = parser.parse_args()
    if not re.fullmatch(r"Vulkan\d+", args.device):
        parser.error("this probe requires an explicit Vulkan device")
    cmd = [args.backend, "-m", args.model, "--device", args.device,
           "-ngl", "99", "--fit", "off", "-c", "2048", "-n", "128",
           "--temp", "0", "--seed", "42", "--jinja", "--reasoning", "off",
           "--conversation", "--single-turn", "--no-display-prompt",
           "--perf", "-v", "-p", PROMPT]
    start = time.monotonic()
    result = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8",
                            errors="replace", timeout=300)
    elapsed = time.monotonic() - start
    if result.returncode:
        print("backend failed; output withheld", file=sys.stderr)
        return 1
    try:
        offload = validate(result.stderr, args.device)
    except ValueError as exc:
        print(f"GPU verification failed: {exc}; output withheld", file=sys.stderr)
        return 1
    print(f"Verified backend report: {offload}; wall time {elapsed:.2f}s")
    for line in result.stderr.splitlines():
        if any(s in line for s in ("using device ", "buffer size =", "load time =",
                                    "prompt eval time =", "eval time =")):
            print(line)
    print("Synthetic output (unvalidated):")
    print(result.stdout)
    return 0


if __name__ == "__main__":
    sys.exit(main())
