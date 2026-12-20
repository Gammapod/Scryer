# Isolated LLamaSharp GPU intent probe

This standalone .NET experiment uses six embedded synthetic inputs and never
dispatches commands, loads the vault, uses application services, or calls a
provider. It does not download a model. It approximates the existing Ollama
intent labels and descriptions, but uses a different model interface and grammar;
it is not a production parser or an Ollama comparison. Expected labels are
provisional manual judgments, not a representative or independently reviewed set.

## Commands

From the repository root in PowerShell, with .NET 10 and a trusted local model:

```powershell
dotnet restore experiments/GpuIntent/GpuIntent.csproj
dotnet run --no-restore --project experiments/GpuIntent -- --self-test
dotnet run --no-restore --project experiments/GpuIntent -- "C:\Dev\Scryer-models\LFM3-1.7B-Q4_K_M.gguf" *> "C:\Users\Scramble\AppData\Local\Temp\opencode\gpu-intent-final.log"
dotnet run --no-restore --project experiments/GpuIntent -- --vulkan "C:\Dev\Scryer-models\LFM3-1.7B-Q4_K_M.gguf" *> "C:\Users\Scramble\AppData\Local\Temp\opencode\gpu-intent-vulkan.log"
$LASTEXITCODE
Select-String -Path "C:\Users\Scramble\AppData\Local\Temp\opencode\gpu-intent-final.log" -Pattern "GPU offload|assigned to device|offload|^Load:|^Case |^Valid:"
```

Restore contacts NuGet. The program itself does not intentionally access the
network; URLs, UNC paths and mapped network drives are rejected, but symlinks
and mounts are not resolved, so this is not network isolation. Native logs
are very verbose and include the local model path. Don't use sensitive paths.
By default the code requests CUDA12 and disables Vulkan; `--vulkan` requests
Vulkan instead. It skips LLamaSharp's environment check
and disables configured automatic fallback; the observed loader nevertheless
tried CPU after CUDA load failure. It prints the runtime's offload-support flag,
warns and exits nonzero when false. A true flag alone is not proof of device
execution: inspect native layer and buffer logs. Even reported offload is not
independent attestation and some operations may still execute on CPU. The
program does not enforce full offload and has no timeout; native crashes,
resource exhaustion and hangs are not contained.

`LLamaSharp`, `LLamaSharp.Backend.Cuda12`, and `LLamaSharp.Backend.Vulkan` are pinned to 1.1.2, listed
and successfully restored from NuGet on 2026-12-19; the backend brings matching
Windows/Linux native packages and CPU dependencies. Native availability does
not establish CUDA runtime or driver compatibility.

The manual prompt format is for the tested LFM3 single-user-turn GGUF with
non-thinking prefix; only architecture is checked, not template or tokenizer.
Other LFM3 files can differ. Each case uses a fresh context, one loaded model,
2048 context, temperature 0, 32 output tokens, the `<|im_end|>` anti-prompt,
and a grammar limiting the object to the four choices. Strict independent JSON
validation rejects duplicate or extra fields, unsupported values and malformed
output. Validity does not imply correct classification. The exit status reflects
validity and reported offload support, not agreement with expected labels or
actual device use. No arguments are extracted or preserved and explicit-command
bypass is not exercised. A fixed order and different inputs confound timing;
first inference is cold only relative to later cases in that process. Timings
include context creation, prompt processing and generation, but not model load;
stop reason and token counts are unknown. No performance comparison is implied.

## Observation, 2026-12-19

Windows x64, .NET SDK 10.0.303, runtime 10.0.16, GTX 1650 4 GiB,
NVIDIA driver 560.94 (`nvidia-smi` reports CUDA 12.6). Existing
`LFM3-1.7B-Q4_K_M.gguf`, SHA-256
`3793e1e6e2266919d6e015287221b41100175a98eddaba92e111aed3b05c93c4`;
metadata reported LFM3, Q4_K Medium, 24 layers, 1.02 GiB.

CUDA12 `ggml-cuda.dll` existed but failed to load; the exact missing dependency
or other cause was not established. The loader also tried CUDA13, then selected
AVX2 CPU despite the fallback setting. Native `llama_supports_gpu_offload()`
reported false, and layer logs assigned 0–24 to CPU. Thus **no GPU timing or
GPU offload was established**. Exit was 1, as intended for no offload support.

One CPU-fallback run loaded in 1.76 s; first inference took 2.72 s, and the five
later inferences took 2.32, 2.22, 2.24, 2.33 and 2.34 s; total 16.18 s.
All six responses were valid `{"choice":"error"}`; only the two cases expected
to be `error` matched, giving 2/6. The other four expected help, scry,
speculate and scry. This is not evidence of useful routing, a security test,
or a fair benchmark. It is a single run with a constrained decoder, no matched
comparison and no GPU result. The synthetic self-test passed separately.

### CUDA dependency diagnosis

The CUDA DLL imports `cudart64_12.dll`, `cublas64_12.dll`, and
`cublasLt64_12.dll`, absent from the original process PATH and output directory.
A diagnostic process added the existing Ollama CUDA 12 directory and this
experiment's AVX2 native directory to PATH. It loaded the CUDA backend and
reported the GTX 1650, 25/25 layers offloaded and a 1040.82 MiB CUDA model
buffer. Inference then crashed before the first result with `CUDA error: the
provided PTX was compiled with an unsupported toolchain` (exit -1073740791).
This is not successful GPU inference or independent attestation. A newer
compatible NVIDIA driver or a compatible backend build may help, but the exact
required driver and whether an update alone resolves the failure are unknown.
Borrowing Ollama DLLs was a diagnostic only, not a supported deployment setup.

### Vulkan observation

With the same model, machine, fixture and settings, the in-repository `--vulkan`
run reported Vulkan0 on the GTX 1650 and 25/25 layers offloaded. Load took
1.07 s; first inference 1.08 s and later cases 0.97–1.11 s. All six choices
were `error`, matching 2/6 provisional labels. A separate earlier process took
6.58 s on its first inference and 1.11 s on each later case. These are two
fixed-order observations, not a controlled benchmark; offload is backend
self-report and classification is not viable on these examples.
