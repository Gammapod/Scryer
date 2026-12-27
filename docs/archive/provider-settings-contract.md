# Provider settings frontend contract: current seam and remaining design

> The production desktop settings host holds a cooperative provider lease for
> its session lifetime. Synthetic checks do not establish live provider or
> frontend behavior.

`IProviderSettings` is an experimental internal seam, not a complete desktop
settings API. Its current `PrepareAsync(configuration)` does not identify whether
the user wants a new OAuth login or to switch to a saved account, expose supported
providers or models, return a reason for cancellation or failure, or require
confirmation for removal. A frontend must not infer these semantics from it.
The separate
`IProviderSettingsCapabilities` interface now defines the proposed typed shape
below, including separate prepare/switch, decline, offline and confirmed removal
operations. The Windows adapter implements saved switching, new OAuth setup,
offline, confirmed removal, staged saved-model changes and separately authorized
OpenRouter and ChatGPT model discovery. Normal Windows desktop startup
supplies this optional service through
`IProviderSettingsSession.ProviderSettings` on its `IInquirySession`. The view
checks for that interface and capability flags; explicit `--offline` does not
provide it. `--settings` is retired. An optional amber panel shows active, saved and offline status and
offers credential-only connection, exact first-model selection and saved-model
changes, saved switching, discovery, offline and confirmed removal
including credential-only entries. Frontend
lifecycle and visual behavior and live OAuth are not proven.

The normal host uses a coordinated saved-provider backend with the separate
`provider-configuration.json`. It restores only an approved exact selection,
or starts offline. If that store is absent, a separately confirmed one-time
legacy ChatGPT import is offered. The panel exposes separately authorized
provider discovery. `Capabilities` supplies the explicitly limited implementation.

## Implemented lifecycle for the frontend

- Read `IProviderSettingsSession.ProviderSettings` and the capability flags.
  `Snapshot()` is local; saved entries do not establish valid credentials. The
  desktop selection is separate from the CLI except for the explicit import.
- `ConnectAccountAsync` explicitly initiates a credential-only browser connection;
  it does not select a model or change the active composer. The snapshot can show
  a connected provider without a model. Use a separately approved saved-model
  proposal to activate its first model. The typed backend uses a write-ahead
  recovery marker and blocks changes after an indeterminate write, including
  after backend restart. There is no independent verification or marker-clear
  workflow. Legacy selection reads and writes check a pre-existing marker but
  older binaries and uncoordinated lower-level callers share credential stores
  and are not covered; do not use them to bypass recovery. Marker file contents
  are flushed, but directory-entry durability under power loss is not guaranteed.
  On success `HasLocalCredential` may be true while `SavedConfiguration` is
  null. `ExistingAccount` prevents replacement. Local presence is not proof
  that a credential is valid.
- For new login, obtain explicit user initiation before `PrepareNewAccountAsync`.
  It opens a browser and may contact the selected provider. Pass a cancellation
  token tied to the setup window; cancellation stops waiting and prevents a late
  local commit. It cannot undo a remote approval or guarantee that a provider did
  not issue a credential. ChatGPT preparation may create a local host identity.
  Accept an exact model ID and display the
  returned disclosure, including cost warnings, before approval.
- OpenRouter discovery is a separate authorized network action, not inference
  consent or activation. Display `GetModelDiscoveryDisclosure`, obtain affirmative
  authorization, and pass a cancellation token to `DiscoverModelsAsync`. It sends
  the saved account credential to OpenRouter, requests a bounded first page and
  marks it potentially incomplete. No pricing or availability is guaranteed.
  ChatGPT discovery may refresh rotating credentials before catalog access;
  cancellation or other ambiguous refresh failure can retain a recovery marker.
  `RecoveryRequired` takes precedence over cancellation; remain offline and seek
  independent review rather than retrying or clearing the marker.
  Cancellation cannot retract a request already sent; shutdown waits for accepted
  work. Offline mocks do not establish provider compatibility.
- An activation proposal is single-use. `ExpiresAt` is an approximate wall-clock
  hint; the host enforces a five-minute monotonic deadline and disposes staged
  credentials even if the view does nothing. Expired, replaced or declined IDs
  return `Stale` on approval. Decline during an inquiry invalidates it and returns
  `Canceled`; if commit has begun decline returns `Busy` and cannot roll it back.
  If another settings operation is running, decline can also return `Busy`;
  retain the ID and retry once it completes or rely on host expiry.
- When `SupportsSavedModelChange` is true, `PrepareSavedModelChangeAsync`
  stages an exact model for an already saved provider **or a connected
  credential without a saved model**, without reopening OAuth.
  Display its returned provider/model and cost disclosure and separately approve
  with `ApproveActivationAsync`; decline does not change the active configuration.
  An ambiguous write fails offline and blocks further changes pending recovery.
  Approval both saves the exact model and selects that provider for inference;
  it is not merely a default-model save. A saved configuration does not establish
  that credentials or a model are valid.
- `ApproveActivationAsync` requires affirmative user approval of that exact
  disclosure. Progress reports `Committing` with `CanCancel=false`; after the
  commit boundary, cancellation does not imply rollback. Shutdown cancels
  in-progress preparation, waits for cleanup and drains accepted work; it does
  not cancel a commit or an active inquiry. A blocked operation may delay close.
- On `RecoveryRequired`, remain offline and refresh the snapshot. A marker blocks
  typed settings changes across backend restart; credential/configuration state
  needs independent review and no in-app repair is implemented. Do not retry,
  delete credentials blindly, or use another entry point to bypass the block.
  Credential and configuration files are not a single atomic transaction.
- Removal requires a separate proposal and confirmation, including for a
  credential-only entry. A credential-only proposal becomes `Stale` if the
  credential is no longer detected or a model appears before confirmation.
  A new removal proposal replaces the previous removal proposal. Removal
  proposals also expire after five minutes. The result reports local and remote outcomes
  separately. ChatGPT revocation may make network requests; OpenRouter local
  removal does not revoke the remote key and directs the user to its key
  management. Cancellation cannot retract an operation already sent.
- Treat progress as a notification, not a rollback guarantee. `Preparing` and
  `WaitingForUser` are reported cancellable; `Committing` is reported
  non-cancellable, but cancellation can still be observed at subsequent boundaries.
  A post-send or post-write cancellation can require recovery. `Busy` does not
  consume a proposal and may be returned before cancellation or validation.
- Refresh `Snapshot()` after an operation. `PriorConfigurationState` is a
  coarse result, not a before/after record; even successful non-offline activation
  can report `Unknown`. The API status enum is broader than this adapter's
  classifications, so provider and storage errors can be reported as `Failed`.
  Global recovery suppresses active and saved entries; that absence does not
  mean credentials were removed. `ConnectionRecoveryRequired` is not an
  implemented per-provider repair workflow.

These mechanisms are tested offline with injected providers and local fixtures,
not live provider compatibility or visual behavior. Supported hosts hold a
cooperative exclusive lease; older binaries and uncoordinated writers do not.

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
  require separate authorization for network activity. Catalog results may be
  incomplete or unavailable; exact validated model entry is an alternative, subject
  to the existing cost warning and activation disclosure.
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
