---
purpose: "Setup and operational guidance for Scryer's model providers."
when_to_read: "Before configuring model-assisted parsing or composition."
when_to_update: "When provider setup, authentication, model selection, or limitations change."
---

# Provider setup

By default, Scryer treats unrecognized input as a scry without a parser and
uses OpenRouter for composition. Ollama can provide an optional intent parser,
and a ChatGPT plan can replace the composer. Explicit commands bypass parsing. See the
[manual](manual.md) for commands and workflows.

Selected vault excerpts or full article bodies are sent to the composition
provider. Speculation can also send recent exchanges. Full-vault compilation is
not an access-control mechanism; review sensitive material before use.

Composition requests use streaming with OpenRouter and ChatGPT. The displayed
entry can precede validation and may subsequently be rejected or interrupted;
it can also be saved in the optional session log. Selection remains buffered.
Support and latency depend on the provider and model; live streaming
compatibility is not guaranteed. See the [manual](manual.md#launch).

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

In an interactive session, `disconnect openrouter` stops using OpenRouter but
retains its saved key; `connect openrouter` reuses it. To remove the local key,
use `disconnect openrouter --forget`. This does **not** revoke the key:
revoke it separately in OpenRouter's key settings. Other already-running Scryer
sessions may retain their loaded key until they exit. To use a different key,
forget the old one, then run `connect openrouter`. A failed connection does not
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

For composition troubleshooting, set `$env:SCRYER_DIAGNOSTICS = "1"` before
launching. For buffered composition responses Scryer prints the HTTP status and
up to 32 KiB of the raw response; failure types may also be printed. Streaming
responses are not captured as raw diagnostics. Diagnostics may expose setting
details or other sensitive response data; review before sharing and do not
enable them for ordinary users. Scryer does not intentionally log the API key
or request body. Disable with `Remove-Item Env:SCRYER_DIAGNOSTICS`.

## Experimental ChatGPT plan sign-in

On Windows, `connect chatgpt` selects ChatGPT, signs in if necessary, and asks
for a model when needed. `disconnect chatgpt` stops using it but retains the
login; `disconnect chatgpt --forget` attempts remote revocation and retains
credentials if revocation cannot be confirmed. Disconnecting the active
provider does not automatically select another. The commands are experimental.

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
