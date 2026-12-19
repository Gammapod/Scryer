# Synthetic GPU inference probe

This is a separate process experiment, not a Scryer provider or .NET integration.
It sends one built-in synthetic question to a local llama.cpp binary, never the
vault. It accepts a local model path and explicit Vulkan device, requests 99
GPU layers, disables automatic fitting, and withholds generated output unless
the backend log reports that device, full nonzero layer offload and a nonzero
GPU model buffer. This checks self-reported logs, not hardware attestation;
some tensors and operations can still run on CPU. The binary is trusted code;
do not use untrusted executables. Logs and generated text are untrusted.

On Windows, download the official
[b13368 Vulkan x64 archive](https://github.com/ggml-org/llama.cpp/releases/download/b13368/llama-b13368-bin-win-vulkan-x64.zip)
and compare its SHA-256 to the release asset digest before extracting. The
observed digest was
`77549767d85ad0fa04d8c5823394baad7b24ee032e2f444b065c65d51e125a07`.
This digest check detects mismatch with GitHub's published metadata; it is not
independent publisher authentication. Dependencies are portable, not installed
system-wide. List available devices using `llama-completion.exe --list-devices`.
Then, with Python 3 and the local GGUF:

```powershell
python -B -m unittest discover -s experiments/GpuSynthetic -p "test_*.py"
python -B experiments/GpuSynthetic/probe.py --backend "C:\path\llama-completion.exe" --model "C:\path\model.gguf" --device Vulkan0
```

The fixture is fixed, not a general prompt interface. Both runs use the model's
embedded Jinja template, request reasoning off, 2048 context, 128 output tokens,
greedy decoding and seed 42. Backend/model defaults can otherwise differ; reasoning
off did not prevent reasoning in the observed outputs. Changing context and
output limits changes memory and quality. Timeout and failures withhold output;
the process may have already used CPU before the log is checked. This is not a
security boundary or production GPU fallback policy.

## Observed run, 2026-12-18

GTX 1650, 4 GiB, driver 560.94, Windows WDDM; Vulkan0 reported 3494 MiB free
before each model load. b13368 as above, release metadata digest matched downloaded
archive. GPU figures below are backend-reported buffers, not independent peak
process VRAM measurements; Windows displayed other GPU activity. Model hashes
identify the local files only; no independently trusted reference was compared.

| Local GGUF | Local SHA-256 | GPU layers | Model / KV / recurrent / compute MiB | Wall | Prompt / decode |
| --- | --- | --- | --- | --- | --- |
| LFM3-1.7B Q4_K_M | `3793e1e6e2266919d6e015287221b41100175a98eddaba92e111aed3b05c93c4` | 25/25 | 1040.82 / 31.50 / 0.61 / 268.77 | 5.39 s | 46 tokens 0.522 s / 88 runs 1.528 s |
| MiniCPM5-2B Q4_K_M | `ec2d5801640099e97d8d7e8003ad4d81f336e757811f03a26173dddf386602fd` | 43/43 | 1340.64 / 84.00 / 0 / 273.02 | 6.28 s | 46 tokens 0.509 s / 127 runs 2.731 s |

Backend load times were 2.82 s and 2.59 s respectively; they overlap prompt
work and must not be added to wall time. Single warm-cache runs are not a
benchmark. LFM3 eventually gave the correct answer but emitted a lengthy reasoning
trace and a closing think tag. MiniCPM5 mentioned the correct answer in its
reasoning but hit the token limit mid-sentence, with no clean final answer.
Neither met the brief-answer instruction. This one trivial example establishes
neither grounding nor general quality; no CPU baseline or longer-context
comparison was performed. The CUDA build was not tested. A fresh .NET 10
temporary-project restore of `LLamaSharp.Backend.Cuda12` 1.1.1 from nuget.org
failed with NU1102: both `.Windows` and `.Linux` dependencies require 1.1.1
but the feed's nearest listed version was 0.30.0. Thus matching LLamaSharp GPU
native assets remain unverified; mixing the b13368 native DLL with an unrelated
managed version is not established to be ABI-safe. The subprocess probe is a
working alternative, not an integrated C# backend.

## Matched synthetic selection and synthesis comparison

`compare.py` uses the two exact, fixed prompt strings in its source. They
approximate Scryer's selection and single-scry response protocols but are not
the actual provider requests or a reproduction of all production instructions,
structured-output enforcement, validation, or workflow. The selection input has
three knowledge candidates and one primary record; synthesis independently
receives fixed knowledge and record evidence, **not the selection output**.
The fixture's supported answer is a frayed cable and resumption on 8 Rainfall;
the record's 6 Rainfall is an earlier conditional prediction, not the event.
K1 is the direct selection; R1 is contextually related. A good synthesis should
distinguish prediction from actual resumption.

```powershell
python -B experiments/GpuSynthetic/compare.py `
  --backend "C:\path\llama-completion.exe" `
  --lfm "C:\path\LFM3-1.7B-Q4_K_M.gguf" `
  --minicpm "C:\path\MiniCPM5-2B-Q4_K_M.gguf" `
  --device Vulkan0 --output "C:\path\new-results.json"
```

The output file must not exist. The script makes eight sequential fresh
processes: CPU then GPU, selection then synthesis, LFM then MiniCPM. Each
same-model/stage pair uses identical input and options except `--device none
-ngl 0` versus `--device Vulkan0 -ngl 99`; fitting is off. Common options:
4096 context, batch 512, 4 threads for both prompt and decode, 256 generated
tokens, greedy temperature 0, seed 42, embedded Jinja chat template, requested
reasoning off. There is no grammar-constrained decoding. `--reasoning off` did
not prevent visible reasoning for either model. Fixed greedy settings are for
comparison, not the publishers' recommended sampling.

The script checks complete JSON, selection schema and offered unique handles,
or synthesis schema, ID range and basic entry validity, including exact complete
fixture-evidence reproduction. These are **approximations**, not calls to the
Scryer validators; they do not evaluate correct evidence use, factual scope or
all app constraints. Failure to verify the requested offload withholds output.
CPU verification requires a backend-reported 0/N offload and no selected Vulkan
device; GPU verification requires a selected device, full nonzero offload and
nonzero GPU model buffer. Both rely on backend logs, not independent hardware
attestation, and CPU work can still occur in the GPU runs.

### Observation, 2026-12-18

One run per cell, Windows on Intel i5-4590 (4 cores/4 threads), GTX 1650
4 GiB WDDM, driver 560.94, b13368 Vulkan build and the same local model hashes
above. Both model files were already present; no network or provider inference
was used. The backend reported 3494 MiB free at each GPU load; `nvidia-smi`
showed 744 MiB in use outside the experiment when sampled. The machine was not
isolated, process and filesystem caches were warm or uncontrolled, and CPU
always ran first. Results are not repeated or statistically characterized.

| Model / stage | Mode | Offloaded | Wall s | Backend load ms | Prefill ms / tokens | Decode ms / runs |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| LFM selection | CPU | 0/25 | 20.38 | 1223 | 2886 / 336 | 15339 / 255 |
| LFM selection | GPU | 25/25 | 12.98 | 3011 | 4830 / 336 | 4424 / 255 |
| LFM synthesis | CPU | 0/25 | 18.70 | 1207 | 2398 / 257 | 14265 / 255 |
| LFM synthesis | GPU | 25/25 | 10.18 | 2829 | 2255 / 257 | 4410 / 255 |
| MiniCPM selection | CPU | 0/43 | 25.58 | 1529 | 4238 / 330 | 19190 / 255 |
| MiniCPM selection | GPU | 43/43 | 12.21 | 2699 | 3427 / 330 | 5590 / 255 |
| MiniCPM synthesis | CPU | 0/43 | 24.11 | 1553 | 3023 / 244 | 18912 / 255 |
| MiniCPM synthesis | GPU | 43/43 | 10.88 | 2565 | 2242 / 244 | 5556 / 255 |

Wall time includes process startup; backend load time overlaps other measured
work and is not additive to prefill. Prefill and decode are backend timings,
not time to a usable answer. LFM GPU model/KV/recurrent/compute buffers were
1040.82/55.50/0.61/270.77 MiB; MiniCPM GPU model/KV/compute were
1340.64/168.00/279.02 MiB. CPU KV/recurrent/compute were
55.50/0.61/274.78 MiB for LFM, and 168.00/0/283.02 MiB for MiniCPM.
CPU model buffers and process peak RAM were not measured; model files are
1,099,627,808 and 1,561,318,368 bytes respectively. Buffer sizes are not
independent process peak VRAM measurements.

**All eight stages failed the mechanical JSON check.** Each used its 256-token
budget producing visible analysis rather than a complete JSON response; exit
code zero is not a successful Scryer task. LFM selection repeated the request
and candidates on both devices and was cut off while enumerating them. MiniCPM
selection also enumerated the candidates; its CPU output began identifying K1
as answering the question, but neither produced a final handle object.
Both LFM synthesis outputs identified the fraying and 8 Rainfall in their
analysis and began discussing the predicted 6 Rainfall; both MiniCPM outputs
similarly restated the evidence, with GPU analysis explicitly identifying the
actual date and prediction. None gave a final entry, evidence IDs or sufficiency
assessment. This does not establish model quality with correct reasoning control,
a longer budget, constrained output or actual provider integration. CPU and GPU
outputs diverged despite greedy settings, so speed comparisons are not evidence of
identical generated content. The full synthetic outputs and metrics from this run
were saved to the local temporary `scryer-gpu-b13368/matched-results.json`; they
are not guaranteed to persist.

## Qwen3.5-4B constrained synthetic probe

`qwen.py` independently runs the same fixed `SELECTION` and `SYNTHESIS`
fixtures in `compare.py`, not a real end-to-end Scryer workflow. Synthesis
always receives its preselected fixture evidence, not the returned handles.
It supplies the embedded model chat template via `--jinja --reasoning off` and
passes stage-specific JSON schemas to llama.cpp `--json-schema`, which compiles
them to grammar constraints. The schemas reflect the application's basic output
shapes, not all its validation or semantics. The experiment separately checks
the JSON, offered handles, evidence ID ranges and basic entry conditions with
`compare.inspect`; it does **not** call the Scryer adapters or validators.
Constraint compliance does not prove factual grounding.

The executable is the same portable b13368 Vulkan binary described above.
The one model downloaded was the LM Studio community quantization of
[Qwen/Qwen3.5-4B](https://huggingface.co/Qwen/Qwen3.5-4B), not a Qwen-published
GGUF and not an image projector:

- Pinned [GGUF download](https://huggingface.co/lmstudio-community/Qwen3.5-4B-GGUF/resolve/f9f88ac3e234be915e23811a6d28ea287bdb927e/Qwen3.5-4B-Q4_K_M.gguf)
  and [repository](https://huggingface.co/lmstudio-community/Qwen3.5-4B-GGUF).
- Local file `C:\Dev\Scryer-models\Qwen3.5-4B-Q4_K_M.gguf`, 2,707,513,696
  bytes; SHA-256 `25082a7dd3776cc3c741c6347d3bd04523f05796607b3fbc32fa3a25dfa1418c`,
  matched the [published LFS metadata](https://huggingface.co/api/models/lmstudio-community/Qwen3.5-4B-GGUF?blobs=true).
  This verifies agreement with publisher-hosted metadata, not independent
  authentication or upstream model equivalence.
- The model and quantization cards state Apache-2.0; consult the
  [license](https://huggingface.co/Qwen/Qwen3.5-4B/blob/main/LICENSE) and model
  terms before redistribution. The downloaded GGUF remains outside this repository.

Reproduce with the existing local runtime and model; the output path must not
exist, and no network or vault access is involved:

```powershell
python -B -m unittest discover -s experiments/GpuSynthetic -p "test_*.py"
python -B experiments/GpuSynthetic/qwen.py `
  --backend "C:\Users\Scramble\AppData\Local\Temp\opencode\scryer-gpu-b13368\bin\llama-completion.exe" `
  --model "C:\Dev\Scryer-models\Qwen3.5-4B-Q4_K_M.gguf" `
  --device Vulkan0 `
  --output "C:\Users\Scramble\AppData\Local\Temp\opencode\scryer-gpu-b13368\qwen-new-results.json"
```

Each fresh process explicitly uses `--device Vulkan0 -ngl 99 --fit off`,
context 2048, batch and microbatch 128, four CPU threads, maximum 256 output
tokens, seed 42, temperature 0.7, top-p 0.8, top-k 20, min-p 0, presence
penalty 1.5 and repeat penalty 1.0. These match Qwen's published non-thinking
general sampling recommendations; context/batch are constrained for this GPU.
The log's template example ends the assistant prefix with an empty
`<think>\n\n</think>` block. That demonstrates the example template rendering,
not universal reasoning suppression; these observed outputs contained no
visible reasoning. Runtime, GPU, GGUF and local scripts are trusted inputs.

### Observation, 2026-12-18

Windows, GTX 1650 4 GiB, WDDM driver 560.94; one fresh process per stage in
the recorded second run. Backend logs reported Vulkan0, 3494 MiB free at model
load, and 33/33 layers offloaded in both stages. Reported GPU buffers per
process: model 2571.63 MiB, KV 64 MiB, recurrent state 50.25 MiB, compute
126.76 MiB. CPU-mapped model buffer was 497.31 MiB and Vulkan-host compute
buffer 5.51 MiB. These are backend-reported buffer sizes, not measured peak
process VRAM; full layer offload is not proof every operation used GPU, and
the log checks are not hardware attestation.

| Stage | Wall | Backend load | Prefill | Decode |
| --- | ---: | ---: | ---: | ---: |
| Selection | 11.26 s | 4377 ms | 5306 ms / 317 tokens | 694 ms / 16 runs |
| Fixed-evidence synthesis | 13.51 s | 4283 ms | 4428 ms / 248 tokens | 3751 ms / 93 runs |

Load timing overlaps prompt work and is not additive. These are two warm or
uncontrolled-cache observations, not latency distributions or comparison
against prior models under matched settings. Exact parsed payloads:

```json
{"handles":["K1","R1"]}
```

```json
{"entry":"The Alder ferry was suspended after a cable inspection found fraying on 3 Rainfall. It resumed service on 8 Rainfall after a replacement cable was fitted. A notice dated 4 Rainfall predicted resumption on 6 Rainfall if repairs proceeded as planned, indicating uncertainty in the original timeline.","evidence_ids":[1,2],"sufficient_evidence":true}
```

Both passed the experiment's mechanical checks. The selection includes the
direct evidence and a related earlier prediction; the synthesis correctly
distinguishes the prediction from actual resumption, but its wording can imply
that the *inspection* itself happened on 3 Rainfall, which the evidence does
not establish. It also includes extra detail not needed for a terse answer.
These are usable synthetic responses with that qualification, not proof of
grounding, reliable relevance or production readiness.

Initially the same model runs were labeled invalid JSON because
`llama-completion` appended its literal display trailer ` [end of text]` after
the JSON. The current harness removes only that exact terminal trailer and
retains both raw and parsed payloads in the results file; it does not extract
JSON from arbitrary text. The recorded second run then passed. Nonzero process
exit or missing full GPU offload withholds generated output and fails the run;
this is a post-execution log check, not prevention of CPU computation. No
silent CPU fallback is presented as success.

## Synthetic end-to-end ScryLookup experiment

`EndToEnd` is a separate .NET console project referencing Scryer. Its fixture
search returns four built-in synthetic hits, including one primary record, with
synthetic local paths; no vault or package is read. The actual `ScryLookup`
two-call path prepares offers, invokes an experimental local adapter, validates
selection, projects **the selected** evidence into synthesis, parses the
adapter response through `TwoCall.Parse` and `SingleScryProtocol.Parse`, and
applies the normal entry validation. It retains selected local paths and
primary-record markers. It does not run the interactive shell, SQLite search,
an existing provider adapter, or a real vault.

The adapter passes the production `TwoCall.Instructions`, `TwoCall.Input`,
`TwoCall.Schema`, `SingleScryProtocol.Instructions`, grouped evidence projection
and `SingleScryProtocol.Schema` to a local subprocess bridge. Unlike ChatGPT's
adapter, it concatenates instructions and the JSON input into **one user
message**, marking input as untrusted; there is no separate system-role message.
That difference can affect model behavior and instruction priority. The prompts
include Scryer's static interface framing but no vault data. The bridge uses the
Qwen sampling, context, grammar and GPU settings above, makes a fresh process per
stage, and checks each successful process's self-reported selected device, full
offload and GPU buffer before exposing its output. A failure stops the workflow;
there is no provider or CPU retry. It attempts to kill the subprocess tree after
a 300-second timeout, but OS-level termination is not guaranteed. Failure
diagnostics can include local paths and synthetic prompt content; normal output
includes synthetic model output and paths. No session log is written. The CLI's
exact trailing ` [end of text]` display marker is removed; malformed JSON then
fails the actual application parser. Log checks are not hardware attestation.

```powershell
dotnet run --project experiments/GpuSynthetic/EndToEnd -- --self-test
dotnet run --project experiments/GpuSynthetic/EndToEnd -- `
  "C:\Users\Scramble\AppData\Local\Temp\opencode\scryer-gpu-b13368\bin\llama-completion.exe" `
  "C:\Dev\Scryer-models\Qwen3.5-4B-Q4_K_M.gguf" Vulkan0
```

### Observation, 2026-12-18

The initial attempt using llama-completion's separate `--system-prompt` exited
with Windows status `0xC0000409` before selection; a minimal standalone
system-prompt invocation reproduced that exit. The precise native failure cause
is unverified. Combining instruction and input into the user message as described
above allowed the next attempt to run; it is not equivalent to the hosted
provider's role separation. No failed attempt fell back to CPU or reached
synthesis.

On the GTX 1650 and Qwen file described above, the successful attempt had
backend-reported **33/33 GPU layers in each stage**, 3494 MiB free before each
load, 2571.63 MiB GPU model, 64 MiB KV, 50.25 MiB recurrent and 126.76 MiB
compute buffers. These are not peak VRAM measurements. Selection wall was
15.31 s; backend load 4464 ms, prefill 9115 ms / 423 tokens, decode 736 ms /
17 runs. Synthesis wall was 19.47 s; load 4288 ms, prefill 11740 ms / 673
tokens, decode 2176 ms / 53 runs. Load overlaps prompt work. These single
uncontrolled runs are not performance distributions.

Actual parsed selector response:

```json
{"handles":["c1","c3"]}
```

`c1` was the ferry closure and `c3` the unrelated Millbank bridge repairs.
The production workflow selected and retained exactly those two synthetic
knowledge paths; the offered primary record `c4` was not selected, so the
observed run did not exercise record projection. A scripted offline check does
exercise preservation and grouping of a selected record, not live model behavior.
The synthesis response was:

```json
{"entry":"The Alder ferry was suspended due to a fraying cable found during inspection. Service resumed after a replacement cable was fitted.","evidence_ids":[1],"sufficient_evidence":true}
```

Production validation returned `Accepted=true` and `SufficientEvidence=true`.
That is a **mechanically accepted but incomplete answer**: it explains the
cause but omits the requested resumption date, 8 Rainfall, even though c1
contains it. The model's sufficiency assessment is therefore incorrect.
Selection of c3 is also irrelevant. Neither acceptance nor evidence IDs prove
relevance, complete answers, grounding or semantic accuracy.

### Open-ended synthetic article summary

The optional `--article` fixture asks **“What is the Glassway Guild?”**.
The exact built-in inquiry and complete multi-paragraph texts for both offered
articles are in [`EndToEnd/ArticleFixture.cs`](EndToEnd/ArticleFixture.cs);
they are fictional and are not read from a vault. The relevant 1,214-character
article describes a voluntary river-navigation cooperative, its flood-era
formation, rotating council, functions, uncertainty over its birthplace, and
limits on its authority and on the currency of route notices. The unrelated
Lantern Garden article describes a greenhouse and seed exchange. Both are
synthetic `SearchHit` sections, not a test of SQLite retrieval or real articles.

```powershell
dotnet run --project experiments/GpuSynthetic/EndToEnd -- `
  "C:\Users\Scramble\AppData\Local\Temp\opencode\scryer-gpu-b13368\bin\llama-completion.exe" `
  "C:\Dev\Scryer-models\Qwen3.5-4B-Q4_K_M.gguf" Vulkan0 --article
```

One run on 2026-12-18 used the same local bridge, model and settings as the
previous end-to-end probe: 2048-token context, 256-token output budget, grammar
schemas, requested non-thinking template and single-user-message instructions
plus projected input. The actual `ScryLookup` trace was:

```text
state=search
state=assess candidates=2
candidates search=2 recent=0
context=truncated stage=selection
state=select-starts candidates=2
state=compose prompt=scry-one-call evidence=1
state=validate valid=true
```

Selection offers use bounded excerpts (up to 500 UTF-16 units); the trace
indicates truncation at that stage, so the selector did not see all of the
long article. It selected `{"handles":["c1"]}`: the relevant knowledge
section at local path `synthetic/glassway-guild.md`, not the garden. Production
lookup projected the entire 1,214-character selected section into synthesis.
The only cited evidence ID was 1. Neither fixture had a primary-record source.

The exact response was:

```json
{"entry":"The Glassway Guild is a cooperative of river pilots, boatwrights, and signal keepers serving settlements along the Eren River. It maintains shared navigation marks and publishes seasonal notices about shifting channels. Its advice is voluntary; its practical influence varies from landing to landing.","evidence_ids":[1],"sufficient_evidence":true}
```

The actual workflow returned `Accepted=true`, `NoMatch=false`, and model
assessment `SufficientEvidence=true`. The answer identifies the cooperative,
its participants, navigation notices and voluntary, varying influence. It omits
the guild's history, the uncertainty about its birthplace, training and repair
work, and the caveat that notices cannot guarantee safe passage. Some omitted
details might reasonably be secondary for an open-ended definition, but this
is a brief introduction rather than a broad article summary. No unsupported
specifics are apparent in this response; its first two sentences reproduce the
article's first two sentences verbatim. Production validation rejects complete
source reproduction, not every partial copy, so acceptance is not proof of
original synthesis, completeness or grounding. Evidence IDs establish only
the model's reported reference, not provenance of each claim.

The backend reported Vulkan0, 3494 MiB free at each load and 33/33 GPU layers
offloaded for both calls. Its model/KV/recurrent/compute GPU buffers were
2571.63/64/50.25/126.76 MiB, not independent peak VRAM measurements. Selection
wall time was 14.81 s, backend load 4724 ms, prefill 8561 ms / 457 tokens,
decode 576 ms / 13 runs. Synthesis wall was 34.17 s, load 4356 ms, prefill
25114 ms / 814 tokens, decode 3353 ms / 82 runs. Load overlaps other timings;
process startup and cache state were uncontrolled. This single response does
not establish general summary quality or real-vault behavior. Log verification
is not hardware attestation; CPU work may still occur.
