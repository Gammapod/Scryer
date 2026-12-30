# Synthetic browser session experiment

Separate from BrowserHello: this loads the shared Avalonia `SessionView` with a
scripted in-memory session and settings. It has no vault, provider, credentials,
persistence, retrieval or model. The ChatGPT and OpenRouter names, saved entries
and credential-presence flags are simulated; no account is connected. It is a UI feasibility experiment, not an engine,
grounding or security test. Other actions are unsupported.
The two fake provider names exist only to exercise settings UI states; they are
not the product's browser provider list. Future web/itch direction is OpenRouter
only, and no real web provider is implemented here.

With the repository's pinned .NET SDK and `wasm-tools` workload installed:

```powershell
dotnet publish experiments/BrowserSession/BrowserSession.csproj -c Release
cd experiments/BrowserSession/bin/Release/net10.0-browser/publish/wwwroot
python -m http.server 8000
```

Open `http://localhost:8000/` over HTTP, not `file:`. Reload after republishing.

1. Submit `stream` as an editorial question. Two cumulative provisional snapshots
   arrive about one second apart, then a fixed accepted response, citation and
   Clockwork garden offer. Most other nonempty inputs follow this path.
2. Click the offer or citation: each starts another scripted turn, not a lookup.
   An offer expires when any new turn is accepted; each successful turn produces
   a fresh ID. A stale ID is rejected, though the normal UI may remove its link
   before it can be clicked.
3. Submit `fail` to see cumulative provisional text interrupted by a scripted
   failed Scry stage. No accepted answer or new offer is created.
4. Submit `transfer` for a synthetic confirmation from `fixture/source-model` to
   `fixture/destination-model`. No turn starts until the exact confirmation is
   explicitly submitted. Accept starts the scripted response; cancel makes no
   automatic retry. Submit `offer transfer`, then select the **Synthetic
   transfer** offer to exercise an offer-bound confirmation. This requires a
   browser frontend that actually presents confirmation; a frontend without a
   browser confirmation UI can only decline it.
5. Open **Provider settings**. Both named providers start with fake saved models.
   Choose **Find available models**; Cancel leaves settings unchanged, while
   **Allow network request** authorizes only a delayed in-memory fixture result:
   no network request occurs. Choose a fake model and select **Change model and
   use provider**, then Decline or Approve its separate activation disclosure.
   Alternatively use **Switch to** for a saved synthetic model. Preparing and
   discovery alone do not activate anything.
6. Use **Remove saved key** or **Sign out and revoke** to view the synthetic
   removal disclosure. Cancel preserves the entry; confirm removes only the
   in-memory fake entry and reports no remote action. Reload the page to reset.
7. For the recovery presentation, close settings, submit `settings recovery`,
   wait for completion, and reopen settings. Changes are blocked. Close settings
   and submit `settings reset` to reset this **fixture-only** flag. This is not
   a real recovery procedure. A running `stream` turn and delayed discovery
   exclude settings/inquiry operations respectively; the UI may disable a
   control rather than show a Busy result.

Fixture snapshots have ordered revisions and independent disposable attachments.
The transfer identities are fixed synthetic labels, not provider configuration.
Confirmation IDs are single-use and bound to the exact question and, for offers,
the exact offer. The contract has no decline notification: cancel means no
confirmation call, and the next unconfirmed command invalidates the pending ID.
The fixture does not simulate real provider confirmation, transport streaming,
search, cancellation through the UI, or production timing and failure behavior.
Settings use ephemeral in-memory state, five-minute proposal expiry, and no
account setup or credential storage. Fake activation does not control the
scripted editorial capability. Real OAuth, billing, network disclosure, durable
storage, provider errors and actual recovery are not exercised. UI labels that
mention network, key deletion or revocation are shared frontend copy, not
operations performed by this fixture.
Run its offline contract checks with
`dotnet run --project experiments/BrowserSession/Checks/Checks.csproj -c Release`.
Publish/restore may access package feeds; the running fixture makes no provider
requests. Browser rendering, interaction, trimming, accessibility and itch
embedding must be tested separately.
