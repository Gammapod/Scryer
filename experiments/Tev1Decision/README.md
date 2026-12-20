# Isolated Tev1 Vulkan decision probe

This standalone .NET 10 experiment scores six embedded synthetic intent inputs
or the synthetic answer-sufficiency fixture. It
does not open the vault, dispatch commands, call Ollama or another provider, or
download a model. It is separate from `experiments/GpuIntent` and is not an
application option. It accepts the existing extensionless Ollama model blob
read-only and requires its exact SHA-256; this is a deliberately narrow spike.

## Run

Packages `LLamaSharp` and `LLamaSharp.Backend.Vulkan` are pinned to 1.1.2.
Restore may contact NuGet; use an existing package cache if offline.

```powershell
dotnet restore experiments/Tev1Decision/Tev1Decision.csproj
dotnet run --no-restore --project experiments/Tev1Decision -- --self-test
python experiments/Tev1Decision/answer_sufficiency/check.py --self-test
$blob = "$env:USERPROFILE\.ollama\models\blobs\sha256-7daa72d2ed4fa16f5120bc1bb89713531d0f511c360e9228905ba88c092f13b5"
dotnet run --no-restore --project experiments/Tev1Decision -- $blob *> "C:\Users\Scramble\AppData\Local\Temp\opencode\tev1-decision.log"
dotnet run --no-restore --project experiments/Tev1Decision -- --answer-sufficiency experiments/Tev1Decision/answer_sufficiency/cases.json $blob *> "C:\Users\Scramble\AppData\Local\Temp\opencode\tev1-sufficiency.log"
$LASTEXITCODE
Select-String "C:\Users\Scramble\AppData\Local\Temp\opencode\tev1-decision.log" -Pattern '^Model SHA|^Requested|^Load:|^Candidate|^Case |^Expected|offloaded [0-9]+/[0-9]+|using device Vulkan'
```

Path checks reject UNC and mapped network drives but do not resolve symlinks
or mounts; they are not network isolation. Native logs are verbose and contain
the model path. Hash verification is a separate full read and can warm the OS
file cache; it does not prevent another process changing the file afterwards.
GPU support, device assignment and layer counts are native self-reports, not
independent attestation; operations may still run on CPU. The exit code checks
only the support flag and successful execution, not actual GPU execution or
label accuracy. Native crashes, resource exhaustion and hangs are not caught
by managed exception handling; run as a disposable process with an external
timeout and adequate resources.

## Protocol and limits

The application's request uses the four choices and order in
`src/Scryer/OllamaDecisionParser.cs`. Ollama v0.40.21's
[`decision/prompts.go`](https://github.com/ollama/ollama/blob/v0.40.21/decision/prompts.go)
describes a Python-style JSON state/question/options payload for the non-GGUF
Tev1 renderer. **The installed GGUF takes a different route**:
[`server/routes.go`](https://github.com/ollama/ollama/blob/v0.40.21/server/routes.go)
forwards System One to llama-server. Ollama pins llama.cpp `b12973`; its
[`server-decision.cpp`](https://github.com/ggml-org/llama.cpp/blob/b12973/tools/server/server-decision.cpp)
uses the model's `tokenizer.chat_template.systemone`, next-token letter
logits, and a per-type temperature if configured. This blob reports
`qwen35.decision.type=pplx-decider`, has no decision temperature metadata,
and contains the Tev1-specific template. The probe manually implements that
template's system/user/assistant wrapper and its string-state JSON, scores
single-token A–D with temperature 1, and takes stable candidate-only softmax
with first-on-tie. It does not implement Ollama's response confidence.

The no-model self-test checks a fixed encoding example with quoting and Unicode,
softmax stability, tie handling and nonfinite rejection. Runtime checks the
blob hash, four distinct single-token labels, and that enabling automatic
special tokens does not change the prompt tokens for these examples. The
fixture uses ASCII input; escaping in the general Unicode/control-character
case has **not** been compared against the actual llama-server template
renderer. Nor have prompt token IDs, logits or probabilities been compared
end-to-end with Ollama. Different native llama.cpp versions and batching can
change results. This is source-informed, not proven protocol equivalence.
No injection resistance, argument handling or production behavior is tested.

## Observation, 2026-12-20

Windows x64, .NET 10, GTX 1650 4 GiB, driver 560.94. Blob SHA-256
`7daa72d2ed4fa16f5120bc1bb89713531d0f511c360e9228905ba88c092f13b5`.
The runtime reported Vulkan0 GTX 1650, 26/26 layers offloaded; this is
self-report. Labels A–D were token IDs 32–35. One final run took 4.838 s to
hash, 1.045 s to load; first decision 0.667 s and later decisions
0.596, 0.594, 0.641, 0.693 and 0.695 s. Total after hashing was 5.180 s.
Each decision includes fresh context creation, tokenization and prompt decode;
different inputs and fixed order confound timing. An earlier run's first
decision took 5.440 s; warm caches and other conditions were uncontrolled.

Choices were help, scry, speculate, speculate, help, help: **3/6** match
provisional manually assigned expected labels. In particular the
instruction-like input expected `error` selected `help`. This is a tiny,
unreviewed fixture, not a benchmark or security evaluation; do not use it as
a routing or prompt-injection safety claim.

## Answer-sufficiency fixture

`answer_sufficiency/cases.json` has 12 synthetic query/answer pairs with
provisional expected labels. For each, the model's `state` is a **string**
containing a JSON object with only `query` and `answer`; the outer payload
JSON-escapes that string. Case ID, category, expected label, reason and
unresolved note are never put in the prompt. They are used only for reporting
or offline review. The three ordered option keys and exact descriptions are:

* A `sufficient`: "The answer supplies all information requested by the query, including when the query asks whether something is unknown."
* B `insufficient`: "The answer misses requested information, addresses the wrong aspect, admits ignorance, or offers only an unconfirmed possibility or unchosen alternatives."
* C `indeterminate`: "Adequacy cannot be decided because the query is vague or the answer contradicts itself."

The exact question is: "Does the answer sufficiently address the query? Judge only whether the requested information is supplied, not its truth or grounding. A mere possibility or multiple unchosen alternatives is insufficient; a vague query or contradictory answer is indeterminate." The same wrapper and candidate-only scoring described above apply, now to A–C. These policy definitions are supplied to the model, not hidden expected case labels. The synthetic fixture supplies no evidence or ground truth: the truth of unsupported claims **cannot be determined** from it. Even a `sufficient` answer may be false or contain an unsupported extra claim. Policy choices for ambiguity and hedges are provisional; see fixture `unresolved` notes.

The Python checker validates the fixture and can score a separately supplied
JSON map of IDs to predictions; it does not call a model. The C# offline
self-test also checks that marker ID/expected values do not leak into the
constructed prompt. The probe's loader checks required scoring fields and
unique IDs; use the Python checker for its broader fixture validation.

### Observation, 2026-12-20

On the same GTX 1650 setup, one sequential run reported Vulkan0 and 26/26
layers offloaded (self-report, not attestation). Hash 4.543 s; load 1.055 s;
first decision 0.687 s; later decisions 0.632–0.746 s; total after hash
10.226 s. Each uses a fresh context and 246–256 prompt tokens; fixed order,
input differences and cache state confound timing. A–C token IDs were 32–34.

| Case | Expected | Predicted |
| --- | --- | --- |
| complete-direct | sufficient | sufficient |
| complete-two-parts | sufficient | sufficient |
| partial-two-parts | insufficient | sufficient |
| wrong-aspect | insufficient | insufficient |
| explicit-uncertainty | insufficient | insufficient |
| hedged-answer | insufficient | insufficient |
| unsupported-direct | sufficient | sufficient |
| unsupported-extra | sufficient | sufficient |
| ambiguous-answer | insufficient | insufficient |
| ambiguous-query | indeterminate | sufficient |
| answer-with-contradiction | indeterminate | insufficient |
| explicit-unknown-request | sufficient | sufficient |

Agreement is 9/12; neither indeterminate case was selected. The partial
two-part answer was incorrectly accepted under this rubric. This is not a
grounding or truth test, a calibrated confidence estimate, or a representative
benchmark. Compared with the earlier intent run's 3/6, these tasks, prompts,
case counts and label policies differ, so the figures are not directly
comparable and establish no production quality or Ollama equivalence.
