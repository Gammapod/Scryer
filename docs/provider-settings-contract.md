# Provider settings frontend contract: current seam and remaining design

`IProviderSettings` is an experimental internal seam, not a complete desktop
settings API. Its current `PrepareAsync(configuration)` does not identify whether
the user wants a new OAuth login or to switch to a saved account, expose supported
providers or models, return a reason for cancellation or failure, or require
confirmation for removal. A frontend must not infer these semantics from it.
The separate
`IProviderSettingsCapabilities` interface now defines the proposed typed shape
below, including separate prepare/switch, decline, offline and confirmed removal
operations. The Windows adapter implements saved switching, new OAuth setup,
offline and confirmed removal; model discovery is unsupported. With explicit
`--offline --settings`, the Windows desktop supplies this optional service through
`IProviderSettingsSession.ProviderSettings` on its `IInquirySession`. The view
checks for that interface and capability flags; standard startup does not
provide it. An optional amber panel shows active, saved and offline status and
offers exact-model new-account setup, saved switching, offline and confirmed
removal. Model discovery and changing a saved model are unavailable. Frontend
lifecycle and visual behavior and live OAuth are not proven.

An opt-in Windows `DesktopInquiryHost.StartOfflineWithSavedSettings` exposes the
older `IProviderSettings` for switching an already populated separate
`provider-configuration.json`, with explicit approval. The explicit desktop flag
uses it. Model discovery remains unavailable.
Its store is not migrated from the CLI's legacy selection. Its `Capabilities`
property supplies the explicitly limited implementation.

## Implemented lifecycle for the frontend

- Read `IProviderSettingsSession.ProviderSettings` and the capability flags.
  `Snapshot()` is local; saved entries do not establish valid credentials. The
  separate model store is not migrated from the CLI.
- For new login, obtain explicit user initiation before `PrepareNewAccountAsync`.
  It opens a browser and may contact the selected provider. Pass a cancellation
  token tied to the setup window; cancellation stops waiting and prevents a late
  local commit. It cannot undo a remote approval or guarantee that a provider did
  not issue a credential. ChatGPT preparation may create a local host identity.
  Model discovery is unavailable; accept an exact model ID and display the
  returned disclosure, including cost warnings, before approval.
- An activation proposal is single-use. `ExpiresAt` is an approximate wall-clock
  hint; the host enforces a five-minute monotonic deadline and disposes staged
  credentials even if the view does nothing. Expired, replaced or declined IDs
  return `Stale` on approval. Decline during an inquiry invalidates it and returns
  `Canceled`; if commit has begun decline returns `Busy` and cannot roll it back.
  If another settings operation is running, decline can also return `Busy`;
  retain the ID and retry once it completes or rely on host expiry.
- `ApproveActivationAsync` requires affirmative user approval of that exact
  disclosure. Progress reports `Committing` with `CanCancel=false`; after the
  commit boundary, cancellation does not imply rollback. Shutdown cancels
  in-progress preparation, waits for cleanup and drains accepted work; it does
  not cancel a commit or an active inquiry. A blocked operation may delay close.
- On `RecoveryRequired`, remain offline and refresh the snapshot. If
  `Snapshot().RecoveryRequired` is false, a confirmed credential may have been
  reconciled to a saved model offline; switch to it only with a new approval.
  If true, settings changes are blocked for that host and credential/configuration
  state needs independent review; no in-app repair is implemented. Do not retry,
  delete credentials blindly, or restart merely to bypass the block.
  Credential and configuration files are not a single atomic transaction.
- Removal requires a separate proposal and confirmation. Removal proposals also
  expire after five minutes. The result reports local and remote outcomes
  separately. ChatGPT revocation may make network requests; OpenRouter local
  removal does not revoke the remote key and directs the user to its key
  management. Cancellation cannot retract an operation already sent.

These mechanisms are tested offline with injected providers and local fixtures,
not live provider compatibility or visual behavior. Settings stores are not
locked across processes; do not run concurrent settings writers.

## Broader design notes

- A local capability snapshot should enumerate providers with explicit platform
  support, saved-configuration status, active selection and model-discovery
  capabilities. It must never expose tokens, account secrets or error response
  bodies. A saved entry is not proof that credentials are usable.
- Separate **Use saved configuration** from **Set up new account** operations.
  Switch uses exactly the saved provider and model and never silently starts OAuth.
  New setup explicitly opens the browser and must not silently overwrite an
  existing account. A later replacement flow needs its own confirmation and
  recovery rules. Preparing either is not consent to inference.
- Model discovery must be a separately initiated operation with provider-specific
  network disclosure: ChatGPT catalog access may refresh credentials and make
  account requests; OpenRouter model availability and prices can change. Discovery
  is not model usage approval, cannot guarantee prices or availability, and may
  require separate authorization for network activity. Until implemented, do not
  promise a catalog; exact validated model entry is a possible fallback, subject
  to the existing paid-use warning and activation disclosure.
- Setup progress and outcome should distinguish busy, user cancellation, provider
  rejection, network failure, invalid response and local storage failure, without
  echoing sensitive provider errors. Cancellation should stop listening and
  prevent a late result from committing locally; it cannot retract a browser
  approval or guarantee that the provider did not issue a remote credential.
  Activation and removal are commit operations and should report when they are
  no longer cancellable. Failures retain the prior approved configuration where
  safely possible; otherwise the host must go offline and say so.
- Show the exact provider, model, recipient, potentially transmitted data,
  automatic/multiple calls and potential costs before approval. Approval is tied
  to one host-issued proposal; stale approvals fail. Never use a saved choice as
  approval of a different provider or model.
- Removal needs a separate explicit confirmation and result describing local
  deletion and remote outcome separately. OpenRouter's documented key deletion
  requires a separate management key, which Scryer will not solicit here; direct
  the user to OpenRouter key management and do not claim local deletion revoked
  the key. ChatGPT revocation can fail; retain retryable credentials as appropriate
  and report the actual outcome. An independent environment key may remain.
- The host, not just the view, must reject changes during an active inquiry.
  The existing coordinator only provides this if all session and settings access
  passes through it. An actual desktop integration needs a single ownership,
  drain and disposal path and tests covering both directions of exclusion.

Offline checks do not establish live OAuth cancellation, provider compatibility,
account access, or frontend rendering.
