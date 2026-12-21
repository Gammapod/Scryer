---
purpose: "Setup and operational guidance for Scryer's model providers."
when_to_read: "Before configuring model-assisted parsing or composition."
when_to_update: "When provider setup, authentication, model selection, or limitations change."
---

# Provider setup

By default, Scryer treats unrecognized input as a scry without a parser and
uses OpenRouter for composition. Ollama can provide an optional intent parser,
and a ChatGPT plan can replace the composer. Explicit commands bypass parsing.
See the [CLI guide](cli.md) for commands and the
[state machine](state-machine.md) for workflows.

Selected vault excerpts or full article bodies are sent to the composition
provider. Speculation can also send recent exchanges. Full-vault compilation is
not an access-control mechanism; review sensitive material before use.

## Provider settings and streaming

The selected provider and disconnected state persist across launches. Connecting
another provider does not change the selection until setup succeeds. An explicit
provider model startup option overrides the saved selection for that launch.
The `connect` menu performs one action per visit; blank or invalid choices cancel.
Offline retains credentials. ChatGPT model selection can contact the provider and
requires Windows; a successful model choice also selects ChatGPT. Guided OpenRouter management supports Windows and experimental
macOS. The menu accepts an OpenRouter model ID for this session only, without
connecting or changing the selected provider. It replaces any startup model for
the rest of the session; restarting returns to the default or a new startup option.
IDs other than `openrouter/free` or those ending in `:free` require an explicit
confirmation that calls may be paid. This naming convention does not verify
pricing; check current prices and spending limits. The model is not persisted,
and model choice itself makes no provider request. Provider/model setup may have
already signed in or refreshed credentials even if later selection or saving fails.
Removing credentials for the active provider first selects offline; failed ChatGPT
revocation retains credentials but does not restore the provider selection.
The menu can request OpenRouter reasoning effort `low` or restore provider
default for the displayed OpenRouter model. The choice persists per model in
`%LOCALAPPDATA%\Scryer\openrouter-model-settings.json`, separately from credentials
and provider selection; the initial choice is provider default, not low. Earlier
session-only overrides do not carry over. There is currently no verified
capability source for automatically selecting low. If the settings file is
invalid or unreadable, OpenRouter requests and settings changes fail until it
is repaired; a failed save leaves the active choice unchanged. It adds
`reasoning: {"effort":"low"}` to every
OpenRouter composition and selection request and retains `require_parameters`.
Unsupported requests can fail; the app cannot verify whether a provider actually
honors the setting. It does not switch composition providers or retry without the
setting. Reasoning can consume the existing output token budget.

ChatGPT has a separate per-model setting to request `reasoning.effort: low`
or leave effort at provider default. Provider default is the initial choice:
the model catalog does not establish support for low. The request is sent on
ChatGPT selection, factual and creative composition, oracle and retained
edge-walk calls. Unsupported settings can be rejected or ignored; Scryer does
not verify model compliance, silently retry without the option, or switch
providers. Reasoning can affect token usage and costs.

The menu also enables or disables experimental **ChatGPT answer** provisional
streaming for the displayed ChatGPT model, **on by default**. The streaming
and reasoning choices are stored per model in
`%LOCALAPPDATA%\Scryer\chatgpt-model-settings.json` (under the platform's
local application-data directory). No credentials are stored in this file.
An existing session-only off choice from the earlier experiment does not carry
over; turn it off again to save an override. If the file is unreadable or
invalid, streaming is off and reasoning uses provider default; changes are
refused until the file is repaired. A failed save leaves current settings
unchanged. Each stored model entry must explicitly contain boolean `Streaming`
and `LowReasoning` fields; a settings-directory path that is a file is unavailable.
Provider selection and both per-model settings stores are loaded into each
process and saved without cross-process locking or merging. Concurrent instances
can retain stale settings and a later save can overwrite another instance's
changes; avoid changing settings in multiple running instances and restart to
reload. This only changes display: ChatGPT transport continues to use SSE
even when provisional display is off.
When enabled, the application extracts the `entry` string incrementally from
the provider's streamed structured JSON; it does not display selection, metadata
or reasoning provisionally. This covers factual scry, oracle, speculation and
apocrypha, including automatic invocations. Fragments are written inline as one
message, without a provisional label. They have not yet been validated. Controls,
line separators and format characters
are rendered as escape sequences. Chunk boundaries are provider-dependent and
the displayed fragments may be incomplete; malformed data or a missing entry
can prevent them from appearing.

Completion and the existing answer validation still run. The trace reports
`state=validate valid=true` or `valid=false`; successful streamed text is not
printed again. A rejected answer is followed by an error. If a stream fails after
display has started but before validation completes, the trace reports
`valid=false reason=incomplete` and the provider error; this means the answer
did not pass the gate, not that validation completed. No-match and empty
selection do not reach validation. Rejected or interrupted
provisional text is not added to session history or evidence, but it cannot be
withdrawn from the terminal. Session logging **does record** provisional text
and markers; external terminal capture may also record it. It can expose material
that final validation would reject, including source reproduction. Enable only
if that disclosure is acceptable. This is not a security or grounding guarantee.
Oracle still validates its completed response for nonempty text and a 3,000-unit
limit, and the adapter checks evidence IDs; those checks do not establish
grounding or disclosure safety. A streamed oracle prints the same validation
trace and error behavior; accepted output enters oracle history only after
validation and is not printed again. Explicit oracle displays its heading
before the provider call, including when that call fails.
For streamed speculation and apocrypha, the normal creative validation still
checks nonempty and bounded text and complete source reproduction; successful
entries are recorded in their existing history kind, not as evidence. A custom
`--start-label` is placed once before the continuation, including when the model
repeats it. While comparing a fragmented opening, initial characters may be held
until they can be distinguished from the label. Labels containing a backslash,
surrogate code units (including emoji), format or separator characters use
buffered presentation instead, preserving the existing label behavior. OpenRouter
output remains buffered; the streaming setting does not change provider requests.
Offline mocks do not establish live compatibility.
The old `connect <provider>` and `disconnect` commands are rejected, not inquiries.

## OpenRouter

On Windows and macOS, if no key is configured, an interactive launch offers to open
OpenRouter in your browser. Sign in and authorize Scryer, and review the key's
credit limit. Windows saves the key encrypted for the current user under
`%LOCALAPPDATA%\Scryer`; macOS saves it in the user's default Keychain. macOS
may ask permission to access the Keychain. The macOS flow has not yet been
verified on a real Mac. To start the flow separately:

```powershell
dotnet run --project src/Scryer -- --openrouter-login
```

In an interactive session, `connect` opens settings. Select offline to retain
credentials, or OpenRouter to reuse its key. The menu's remove-key action asks
for confirmation and selects offline if OpenRouter was active. This does **not** revoke the key:
revoke it separately in OpenRouter's key settings. Other already-running Scryer
sessions may retain their loaded key until they exit. To use a different key,
remove the old one, then select OpenRouter in `connect`. A failed connection does not
restore the removed key. Guided sign-in on Linux is not implemented yet. Alternatively,
set `OPENROUTER_API_KEY` before starting Scryer. In PowerShell:

```powershell
$env:OPENROUTER_API_KEY = "your-key"
```

Do not commit the key. The environment variable takes precedence over the saved
key and is not itself saved. Disconnecting does not remove the environment
variable; it is used again if OpenRouter is selected. Help and other deterministic commands remain
available without a key.
`openrouter/free` is the default composer; free models may be unavailable,
rate-limited, or vary in quality, and there is no automatic paid fallback.

Use `--openrouter-model <model>` to select a composition model. Models other
than `openrouter/free` and IDs ending in `:free` require `--allow-paid`; verify
pricing and spending limits first. Explicit models other than `openrouter/free`
disable provider fallback. This option cannot be combined with `--chatgpt-model`.
Alternatively choose an OpenRouter model ID through `connect`. This is a
session-only override, including over a startup choice, and does not select a
provider or make a network request. The same name-based free rule applies;
other IDs require a fresh confirmation of potential paid calls. It does not
verify pricing. Both free and paid menu choices are forgotten on restart.
OpenRouter live answer streaming is not implemented.

For composition troubleshooting, set `$env:SCRYER_DIAGNOSTICS = "1"` before
launching. Scryer prints the HTTP status, up to 32 KiB of the raw provider
response, and the failure type to standard error. Diagnostics may expose setting
details or other sensitive response data; review before sharing and do not
enable them for ordinary users. Scryer does not intentionally log the API key
or request body. Disable with `Remove-Item Env:SCRYER_DIAGNOSTICS`.

## Experimental ChatGPT plan sign-in

On Windows, the `connect` menu selects ChatGPT, signs in if necessary, and asks
for a model when needed; a separate menu action changes the model. Select offline
to retain the login. The confirmed sign-out action attempts remote revocation and retains
credentials if revocation cannot be confirmed. Disconnecting the active
provider does not automatically select another; failed revocation leaves it offline.
The controls are experimental.

On Windows, from the repository root, attempt first-time sign-in with:

```powershell
dotnet run --project src/Scryer -- --chatgpt-login
```

This opens the system browser and asks for ChatGPT plan-use consent. Scryer
checks the returned identity and plan scope, then saves credentials encrypted
with Windows DPAPI for the current Windows user under `%LOCALAPPDATA%\Scryer`.
A stable host ID is stored there separately. Running the command again
reauthorizes the saved registration and replaces credentials only after the
same account identity is verified. Non-Windows storage and multiple account
selection are not implemented.

List visible account models and opt into one:

```powershell
dotnet run --project src/Scryer -- --chatgpt-models
dotnet run --project src/Scryer -- --chatgpt-model <model-slug>
```

ChatGPT composition sends the inquiry and selected evidence to OpenAI and uses
your plan; there is no automatic provider fallback. The default composer remains
OpenRouter. Plain questions do not require OpenRouter when ChatGPT composition
is selected.

To sign out and revoke the renewable session:

```powershell
dotnet run --project src/Scryer -- --chatgpt-logout
```

The command retains the account registration and host ID for later sign-in.
If revocation cannot be confirmed, it retains credentials and reports failure;
retry or disconnect the app in ChatGPT settings. Sign-out and reauthorization
have mocked tests but have not been tested live. Model listing and composition
may refresh the login and rotate the refresh token; a successful remote rotation
followed by a failed local save can require reauthorization.

One user-reported live first login and manual shallow/deep composition sessions
succeeded; live refresh, structured output, and broader composition compatibility
remain unverified. Composition, model-catalog and token HTTP failures may show a
status, recognized error code and bounded request ID; composition may also show
an allowlisted parameter name. Arbitrary provider messages, unknown codes and
request IDs outside the accepted format are omitted.

## Ollama decision parser

Install a decision-capable Ollama version and a local model, and ensure Ollama
is running. For example, with `tev1:0.8b` already installed:

```powershell
dotnet run --project src/Scryer -- --ollama-decision tev1:0.8b
```

The experimental parser makes local requests to `127.0.0.1:11434`, rejects
`:cloud` model names, and has no automatic remote fallback. It can misclassify
inputs. It selects an intent but does not extract arbitrary arguments; for a
scry or speculation it passes the original input as the inquiry. Explicit
commands bypass parsing. This option does not change the composer: OpenRouter
still needs its key unless `--chatgpt-model` is selected. The two options can
be used together.
