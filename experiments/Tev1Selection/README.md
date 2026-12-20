# Synthetic Tev1 selection probe

This isolated experiment approximates, but does not reproduce, Scryer's
selector. It uses seven embedded synthetic fixtures, no vault or provider,
and an existing hash-identified local Tev1 blob. It selects a remaining
candidate or STOP up to three times, using fresh contexts and letter logits.
It checks offered, distinct handles and the three-item limit independently;
it does not invoke application validation. Expected sets are provisional and
not independently reviewed. It omits actual selection history, introductions
and aliases and does not test the full production projection.

```powershell
dotnet run --project experiments/Tev1Selection -- --self-test
$model = "$env:USERPROFILE\.ollama\models\blobs\sha256-7daa72d2ed4fa16f5120bc1bb89713531d0f511c360e9228905ba88c092f13b5"
dotnet run --project experiments/Tev1Selection -- $model
```

Restore may access NuGet. The probe requests Vulkan and logs native diagnostics,
including the model path. Its local-path checks do not resolve filesystem links;
native crashes and hangs are not contained and it has no timeout. The offload
support flag and native device/layer reports are not independent attestation.
The model protocol is source-informed, not proven equivalent to Ollama.
It tests no more than four candidate choices plus STOP, not the full offer size.

## Observation, 2026-12-20

On GTX 1650, the runtime reported Vulkan0 and 26/26 layers offloaded. Hashing
took 4.535 s and loading 1.052 s. Two fixed-order passes produced:

| Case | Expected → selected | Initial tokens | First / second seconds |
| --- | --- | ---: | ---: |
| Zero offered | [] → [] | no prompt | .001 / .000 |
| No match | [] → [] | 256 | 5.429 / .710 |
| One relevant | [c1] → [c1] | 256 | 1.425 / 1.417 |
| Two relevant | [c1,c2] → [c2,c1] | 314 | 4.295 / 2.503 |
| Three relevant | [c1,c2,c3] → [c3,c2] | 373 | 2.718 / 2.718 |
| Long distractor and late detail | [c2] → [c2] | 408 | 2.093 / 2.092 |
| Oversized | [c1] → not scored | 4,703 | .077 / .074 |

The zero-offer case skips inference. Both passes matched four of five
nonempty, non-overflow cases. The 4,703-token prompt exceeded both the
2,048-token context and this setup's 512-token batch and was rejected without
decoding. Each selection can repeat prompt processing; timings include context
creation and tokenization, and order and cache effects are uncontrolled.
This tiny fixture is not a benchmark or a provider latency comparison. Real
selector inputs can be much larger and include additional recent candidates.
